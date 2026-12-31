using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;
using TerseSharp.Core.Impact;

namespace TerseSharp.UnitTests.Impact.Net;

internal sealed class NetRun(int seed, CancellationToken cancellationToken, bool isJoined = false) : IDisposable
{
    private const int ChainLength = 25;

    private readonly AdhocWorkspace workspace = new();
    private readonly Random random = new(seed);
    private readonly Stack<Solution> landed = [];
    private readonly Dictionary<string, int> scopes = [with(StringComparer.Ordinal)];

    public List<string> Mismatches { get; } = [];

    public IReadOnlyDictionary<string, int> Scopes => scopes;

    public void Dispose() => workspace.Dispose();

    public Solution Begin() => NetSolution.Create(workspace);

    public async Task ChainsAsync(int edits)
    {
        var origin = Begin();
        var current = origin;

        for (var done = 0; done < edits; done++)
        {
            if (done % ChainLength is 0)
            {
                landed.Clear();
                current = origin;
            }

            current = await NextAsync(current);
        }
    }

    public async Task ShapesAsync(Solution origin)
    {
        foreach (var shape in NetShape.All)
        {
            var edited = await NetTexts.ChangedAsync(origin, shape) ?? throw new InvalidOperationException(shape.Name + " does not fit its file");

            await JudgedAsync(shape.Name, origin, edited, isLanding: true);

            if (await NetTexts.ChangedAsync(edited, shape) is { } restored)
                await JudgedAsync(shape.Name + ", taken back", edited, restored, isLanding: true);
        }
    }

    private async Task<Solution> NextAsync(Solution current)
    {
        if (landed.Count > 0 && random.Next(12) is 0)
            return landed.Pop();

        var drawn = isJoined && random.Next(3) is 0 ? await RenamedAsync(current) : await DrawnAsync(current);

        if (drawn.Edited is { } first && random.Next(6) is 0 && await DrawnAsync(first) is { Edited: { } both } second)
            drawn = new(drawn.Name + " + " + second.Name, both);

        if (isJoined && drawn.Edited is { } lone)
            drawn = drawn with { Edited = await SpreadAsync(lone) };

        if (drawn.Edited is not { } plain)
            return current;

        var edited = await LayeredAsync(current, plain);
        var fate = random.Next(8);
        var broke = await GuardedAsync(drawn.Name, current, edited, isLanding: fate is not 0);

        if (fate is 0 || (broke && fate is not 1))
            return current;

        landed.Push(current);

        return edited;
    }

    private async Task<DrawnEdit> RenamedAsync(Solution current)
    {
        var ungenerated = NetRenames.Ungenerated(current);
        var documents = NetRenames.Authored(ungenerated);
        var document = documents[random.Next(documents.Length)];
        var symbols = await NetRenames.DeclaredAsync(document, cancellationToken);

        if (symbols is [])
            return new(document.Name, Edited: null);

        var symbol = symbols[random.Next(symbols.Length)];
        var name = random.Next(4) is 0 ? symbols[random.Next(symbols.Length)].Name : symbol.Name + "Anew";

        return new("renamed " + symbol.ToDisplayString() + " to " + name, await NetRenames.RenamedAsync(current, ungenerated, new(symbol, name), cancellationToken));
    }

    private async Task<Solution> SpreadAsync(Solution edited)
    {
        var spread = edited;

        for (var left = random.Next(1, 4); left > 0; left--)
        {
            var documents = NetRenames.Authored(spread);
            var document = documents[random.Next(documents.Length)];

            if (document.FilePath is { } path)
                spread = NetTexts.Written(spread, path, NetLayer.Touched(await NetTexts.ReadAsync(document), Parsing(document)));
        }

        return spread;
    }

    private async Task<Solution> LayeredAsync(Solution current, Solution edited)
    {
        var layers = random.Next(4);
        var layered = edited;

        foreach (var document in edited.GetChanges(current).GetProjectChanges().SelectMany(static moved => moved.GetChangedDocuments().Concat(moved.GetAddedDocuments())).Select(edited.GetDocument).OfType<Document>())
        {
            if (layers is 1 or 2)
                layered = await TouchedAsync(layered, document, around: layers is 2);

            if (random.Next(5) is 0 && layered.GetDocument(document.Id) is { FilePath: { } path } touched)
                layered = NetTexts.Written(layered, path, NetLayer.Dressed(await NetTexts.ReadAsync(touched), Parsing(document), random));
        }

        return layered;
    }

    private static async Task<Solution> TouchedAsync(Solution edited, Document document, bool around)
    {
        var types = NetLayer.Declared(await NetTexts.ReadAsync(document), Parsing(document));
        var touched = edited;

        foreach (var near in document.Project.Documents.Where(near => near.Id == document.Id || around))
        {
            var text = await NetTexts.ReadAsync(near);

            if (near.FilePath is { } path && (near.Id == document.Id || Array.Exists(types, type => text.Contains(type, StringComparison.Ordinal))))
                touched = NetTexts.Written(touched, path, NetLayer.Touched(text, Parsing(document)));
        }

        return touched;
    }

    private static CSharpParseOptions Parsing(Document document) => (CSharpParseOptions)(document.Project.ParseOptions ?? CSharpParseOptions.Default);

    private async Task<DrawnEdit> DrawnAsync(Solution current)
    {
        if (random.Next(3) > 0)
        {
            var shape = NetShape.All[random.Next(NetShape.All.Length)];

            return new(shape.Name, await NetTexts.ChangedAsync(current, shape));
        }

        if (random.Next(6) is 0)
        {
            var arrived = NetMutation.Arrived(random);

            return new("arrived " + arrived.ReplaceLineEndings(" "), NetTexts.Written(current, NetSolution.PathOf(random.Next(4) is 0 ? "App/New.cs" : "Lib/New.cs"), arrived));
        }

        var documents = NetRenames.Authored(current);

        return await MutatedAsync(current, documents[random.Next(documents.Length)]);
    }

    private async Task<DrawnEdit> MutatedAsync(Solution current, Document document)
    {
        var text = await NetTexts.ReadAsync(document);

        return NetMutation.Of(text, Parsing(document), random) is { } mutated
            ? new("mutated " + document.Name + ": " + NetTexts.Difference(text, mutated), NetTexts.Written(current, document.FilePath ?? string.Empty, mutated))
            : new(document.Name, Edited: null);
    }

    private async Task<bool> GuardedAsync(string name, Solution before, Solution after, bool isLanding)
    {
        try
        {
            return await JudgedAsync(name, before, after, isLanding);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            Mismatches.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"seed {seed}: {name} [stopped on {failure.GetBaseException()}]"));

            return true;
        }
    }

    private async Task<bool> JudgedAsync(string name, Solution before, Solution after, bool isLanding)
    {
        DocumentId[] changed = [.. after.GetChanges(before).GetProjectChanges().SelectMany(static moved => moved.GetChangedDocuments().Concat(moved.GetAddedDocuments()).Concat(moved.GetRemovedDocuments()))];
        var change = new SolutionChange(before, after, changed, NetSolution.Root);
        var plan = await ImpactPlanner.GuessedAsync(change, cancellationToken);
        var judged = await JudgedTally.OfAsync(plan, change.Root, cancellationToken);

        if (!await plan.Regenerated)
        {
            EditedCompilations.Forget(after);
            plan = await ImpactPlanner.PlanAsync(change, cancellationToken);
            judged = await JudgedTally.OfAsync(plan, change.Root, cancellationToken);
        }

        var expected = NetTruth.Delta(await NetTruth.OfAsync(before.Projects, cancellationToken), await NetTruth.OfAsync(after.Projects, cancellationToken));

        var known = Mismatches.Count;

        Compare(name + " [" + Scope(plan) + "]", expected, NetTruth.Delta(judged.Baseline, judged.Current));

        if (Mismatches.Count > known)
            Mismatches.Add(await NetTexts.ShownAsync(change));

        if (isLanding)
            await CarriedAsync(name, change);

        return Array.Exists(expected, static moved => moved.StartsWith('+'));
    }

    private async Task CarriedAsync(string name, SolutionChange change)
    {
        EditedCompilations.Settle(change.After, EditGate.Dependents(change.After, change.Changed));

        foreach (var project in change.Changed.Select(static id => id.ProjectId).Distinct().Select(change.After.GetProject).OfType<Project>())
        {
            if (await project.CompiledAsync(cancellationToken) is not { } compilation)
                continue;

            var held = EditGate.Tallied(await SuppressedDiagnostics.CompilerAsync(project, compilation, cancellationToken), change.Root);

            Compare(name + " [baseline of " + project.Name + "]", [], NetTruth.Delta(await NetTruth.OfAsync([project], cancellationToken), held));
        }
    }

    private void Compare(string name, string[] expected, string[] found)
    {
        if (!expected.SequenceEqual(found, StringComparer.Ordinal) && !NetTruth.IsReworded(expected, found))
            Mismatches.Add(string.Join("\n   ", [string.Create(System.Globalization.CultureInfo.InvariantCulture, $"seed {seed}: {name}"), .. expected.Except(found, StringComparer.Ordinal).Select(static line => "missed " + line), .. found.Except(expected, StringComparer.Ordinal).Select(static line => "extra " + line)]));
    }

    private string Scope(ImpactPlan plan)
    {
        var scope = Reach(plan) + (Array.Exists(plan.Own, static own => own.Whole) ? ", own whole" : ", own in part") + (plan.Own.Length > 1 ? ", joined" : string.Empty);

        scopes[scope] = scopes.GetValueOrDefault(scope) + 1;

        return scope;
    }

    private static string Reach(ImpactPlan plan) => plan switch
    {
        { Narrowed: true } => "project",
        { Documents: null } => "dependents",
        _ => "named",
    };

    private readonly record struct DrawnEdit(string Name, Solution? Edited);
}
