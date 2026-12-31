using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;
using TerseSharp.Core.Impact;

namespace TerseSharp.UnitTests.Impact;

internal sealed record ImpactVerdict(ImpactPlan Plan, string[] Introduced, string[] Expected, bool Replanned)
{
    public string[] Trees =>
        [.. (Plan.Own is [{ Trees: { } trees }] ? trees.After : []).Select(static tree => Path.GetFileName(tree.FilePath)).Order(StringComparer.Ordinal)];

    public string[] Compiled =>
    [
        .. Plan.Dependents.Select(static impact => impact.Trees is { } trees
            ? impact.Project.After.Name + ":" + string.Join('+', trees.After.Select(static tree => Path.GetFileName(tree.FilePath)).Order(StringComparer.Ordinal))
            : impact.Project.After.Name),
    ];
}

internal sealed class ImpactProbe : IDisposable
{
    private static readonly CSharpCompilationOptions Options = new(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Enable);

    private readonly AdhocWorkspace workspace = new();
    private readonly ProjectId core = ProjectId.CreateNewId();
    private readonly ProjectId caller = ProjectId.CreateNewId();
    private Solution solution;

    public ImpactProbe() => solution = workspace.CurrentSolution
        .AddProject(Library(core, "Core"))
        .AddProject(Library(caller, "Caller"))
        .AddProjectReference(caller, new ProjectReference(core));

    public ImpactProbe Core(string name, string source) => Added(core, name, source);

    public ImpactProbe Caller(string name, string source) => Added(caller, name, source);

    public ImpactProbe Generated(IIncrementalGenerator generator, bool dependent = false)
    {
        solution = solution.AddAnalyzerReference(dependent ? caller : core, new GeneratorReference(generator.AsSourceGenerator()));

        return this;
    }

    public ImpactProbe Padded()
    {
        for (var index = 0; index < 12; index++)
        {
            var name = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Pad{index}");

            Added(caller, name + ".cs", "public class " + name + " { }");
        }

        return this;
    }

    public async Task<ImpactVerdict> EditedAsync(string name, string source)
    {
        var id = solution.GetProject(core)?.Documents.Single(document => string.Equals(document.Name, name, StringComparison.Ordinal)).Id ?? throw new InvalidOperationException(name);

        return await JudgedAsync(solution.WithDocumentText(id, SourceText.From(source)), id);
    }

    public ImpactProbe Markup(string name, string text)
    {
        solution = solution.AddAdditionalDocument(DocumentId.CreateNewId(caller), name, text, filePath: PathOf(name));

        return this;
    }

    public async Task<ImpactVerdict> EditedTogetherAsync(params (string Name, string Source)[] edits)
    {
        var edited = solution;
        List<DocumentId> changed = [];

        foreach (var (name, source) in edits)
        {
            var id = solution.GetDocumentIdsWithFilePath(PathOf(name)).Single();
            var text = SourceText.From(source);

            if (edited.ContainsAdditionalDocument(id))
            {
                edited = edited.WithAdditionalDocumentText(id, text);
            }
            else
            {
                edited = edited.WithDocumentText(id, text);
                changed.Add(id);
            }
        }

        return await JudgedAsync(edited, [.. changed]);
    }

    public async Task<ImpactVerdict> CreatedAsync(string name, string source)
    {
        var id = DocumentId.CreateNewId(core);

        return await JudgedAsync(solution.AddDocument(id, name, source, filePath: PathOf(name)), id);
    }

    public void Dispose() => workspace.Dispose();

    private async Task<ImpactVerdict> JudgedAsync(Solution edited, params DocumentId[] ids)
    {
        var token = TestContext.Current.CancellationToken;
        var change = new SolutionChange(solution, edited, ids, AppContext.BaseDirectory);
        var plan = await ImpactPlanner.GuessedAsync(change, token);
        var judged = await JudgedTally.OfAsync(plan, change.Root, token);
        var replanned = !await plan.Regenerated;

        if (replanned)
        {
            EditedCompilations.Forget(edited);
            plan = await ImpactPlanner.PlanAsync(change, token);
            judged = await JudgedTally.OfAsync(plan, change.Root, token);
        }

        return new(plan, Delta(judged.Baseline, judged.Current), Delta(await WholeAsync(solution, token), await WholeAsync(edited, token)), replanned);
    }

    private static string[] Delta(EditGate.Tally before, EditGate.Tally after) =>
        [.. Moved(before.Errors, after.Errors).Concat(Moved(before.Warnings, after.Warnings)).Order(StringComparer.Ordinal)];

    private static IEnumerable<string> Moved(Dictionary<string, int> before, Dictionary<string, int> after) => before.Keys
        .Union(after.Keys, StringComparer.Ordinal)
        .Select(key => (Key: key, Count: after.GetValueOrDefault(key) - before.GetValueOrDefault(key)))
        .Where(static moved => moved.Count is not 0)
        .Select(static moved => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{moved.Count:+0;-0} {moved.Key}"));

    private static async Task<EditGate.Tally> WholeAsync(Solution judged, CancellationToken cancellationToken)
    {
        var found = ImmutableArray<Diagnostic>.Empty;

        foreach (var project in judged.Projects)
        {
            if (await project.GetCompilationAsync(cancellationToken) is { } compilation)
                found = found.AddRange(compilation.Clone().GetDiagnostics(cancellationToken));
        }

        return EditGate.Tallied(found, AppContext.BaseDirectory);
    }

    private ImpactProbe Added(ProjectId project, string name, string source)
    {
        solution = solution.AddDocument(DocumentId.CreateNewId(project), name, source, filePath: PathOf(name));

        return this;
    }

    private static string PathOf(string name) => Path.Combine(AppContext.BaseDirectory, name);

    private static ProjectInfo Library(ProjectId id, string name) => ProjectInfo.Create(
        id,
        VersionStamp.Default,
        name,
        name,
        LanguageNames.CSharp,
        compilationOptions: Options,
        parseOptions: new CSharpParseOptions(LanguageVersion.Preview),
        metadataReferences: [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]);

    public ImpactProbe Runnable()
    {
        solution = solution.WithProjectCompilationOptions(core, Options.WithOutputKind(OutputKind.ConsoleApplication));

        return this;
    }
}
