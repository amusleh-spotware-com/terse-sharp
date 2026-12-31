using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using TerseSharp.Core.CodeRules;
using TerseSharp.Core.Impact;

namespace TerseSharp.Core;

internal sealed record PolicyScan(IReadOnlyList<PolicyFinding> Findings, ImmutableArray<string> Notes, ImmutableArray<string> Skipped)
{
    public static async Task<PolicyScan> OfAsync(PolicyTarget target, PolicyOptions options, CancellationToken cancellationToken)
    {
        Document[] documents = [.. target.Documents()];
        var found = new IReadOnlyList<PolicyFinding>[documents.Length];
        var shared = new RuleContext(options, null) { Token = cancellationToken };

        await Parallel.ForAsync(
            0,
            documents.Length,
            ParallelWork.Options(cancellationToken),
            async (index, token) => found[index] = await documents[index].GetSyntaxRootAsync(token).ConfigureAwait(false) is { } root
                ? await FoundAsync(documents[index], root, shared with { Path = PositionFormat.Relative(target.Root, documents[index].FilePath), Project = target.Around(documents[index]), Edited = documents[index].Project }).ConfigureAwait(false)
                : []).ConfigureAwait(false);

        return new([.. found.SelectMany(static findings => findings)], [.. shared.Notes.Keys.Order(StringComparer.Ordinal)], [.. shared.Skipped.Keys.Order(StringComparer.Ordinal)]);
    }

    private static async Task<IReadOnlyList<PolicyFinding>> FoundAsync(Document document, SyntaxNode root, RuleContext shared)
    {
        var scoped = PolicyScope.For(shared.Options, shared.Path);
        var judged = shared with { Options = scoped.Options };
        var context = PolicyService.NeedsModel(root, shared.Path, shared.Options) || CodeRuleScan.NeedsModel(root, scoped.Options, shared.Path)
            ? judged with
            {
                Model = await document.ModelAsync(shared.Token).ConfigureAwait(false),
                Compilations = await CompilationsAsync(document, shared.Token).ConfigureAwait(false),
            }
            : judged;

        return TestScope.Judged(
            document.Project,
            [.. PolicyService.Inspect(root, shared.Path, shared.Options, context.Model), .. CodeRuleScan.Findings(root, context, scoped.Match)]);
    }

    private static async Task<ImmutableArray<Compilation>> CompilationsAsync(Document document, CancellationToken cancellationToken)
    {
        var solution = document.Project.Solution;
        var owners = document.GetLinkedDocumentIds().Select(id => solution.GetProject(id.ProjectId)).Prepend(document.Project).OfType<Project>();
        var compilations = ImmutableArray.CreateBuilder<Compilation>();

        foreach (var owner in owners)
        {
            if (await owner.CompiledAsync(cancellationToken).ConfigureAwait(false) is { } compilation)
                compilations.Add(compilation);
        }

        return compilations.ToImmutable();
    }
}

internal readonly record struct PolicyTarget(Solution Solution, IReadOnlyList<DocumentId> Changed, string Root)
{
    public bool IsRelocation { get; init; }

    public Solution? Held { get; init; }

    public Project Around(Document document) => Held?.GetProject(document.Project.Id) ?? document.Project;

    public PolicyFinding[] Introduced(IReadOnlyList<PolicyFinding> held, IReadOnlyList<PolicyFinding> current) =>
        IsRelocation ? [.. PolicyRelocation.Charged(held, current)] : PolicyGate.Introduced(held, current);

    public IEnumerable<Document> Documents()
    {
        foreach (var id in Changed)
        {
            if (Solution.GetDocument(id) is { } document && IsJudged(document))
                yield return document;
        }
    }

    private bool IsJudged(Document document) =>
        string.Equals(document.Project.Language, LanguageNames.CSharp, StringComparison.Ordinal)
        && !GeneratedCode.IsGenerated(Root, document.FilePath);
}
