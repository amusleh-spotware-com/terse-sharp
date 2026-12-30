using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using TerseSharp.Core.CodeRules;
using TerseSharp.Core.Impact;

namespace TerseSharp.Core;

internal sealed record PolicyScan(IReadOnlyList<PolicyFinding> Findings, ImmutableArray<string> Notes, ImmutableArray<string> Skipped)
{
    public static async Task<PolicyScan> OfAsync(PolicyTarget target, PolicyOptions options, CancellationToken cancellationToken)
    {
        var found = ImmutableArray.CreateBuilder<PolicyFinding>();
        var shared = new RuleContext(options, null) { Token = cancellationToken };

        foreach (var document in target.Documents())
        {
            if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } root)
                found.AddRange(await FoundAsync(document, root, shared with { Path = PositionFormat.Relative(target.Root, document.FilePath), Project = target.Around(document), Edited = document.Project }).ConfigureAwait(false));
        }

        return new(found.ToImmutable(), [.. shared.Notes.Keys.Order(StringComparer.Ordinal)], [.. shared.Skipped.Keys.Order(StringComparer.Ordinal)]);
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
