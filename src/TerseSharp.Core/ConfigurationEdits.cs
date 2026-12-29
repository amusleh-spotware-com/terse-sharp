using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal readonly record struct ConfigurationEdit(LoadedWorkspace Workspace, Solution Before, ISymbol Symbol, Func<Solution, ISymbol, Task<Solution?>> Rewrite);

internal static class ConfigurationEdits
{
    public static async Task<LinkedEdit> CompletedAsync(ConfigurationEdit edit, LinkedEdit loaded, CancellationToken cancellationToken)
    {
        var sites = await InactiveReferences.SitesAsync(edit.Workspace, edit.Before, edit.Symbol, cancellationToken).ConfigureAwait(false);

        if (await OtherBuild.CompilingAsync(edit.Before, edit.Workspace.Load.Axes, sites, cancellationToken).ConfigureAwait(false) is not { } other
            || await RewrittenAsync(edit, other.Solution, cancellationToken).ConfigureAwait(false) is not { } rewritten)
        {
            return loaded;
        }

        var joined = await JoinedAsync(new Join(edit.Before, loaded, other, rewritten), cancellationToken).ConfigureAwait(false);

        return !ReferenceEquals(joined.Solution, loaded.Solution) && await ProvenAsync(other, joined, edit.Symbol.Name, cancellationToken).ConfigureAwait(false) ? joined : loaded;
    }

    private static async Task<Solution?> RewrittenAsync(ConfigurationEdit edit, Solution other, CancellationToken cancellationToken) =>
        edit.Symbol.GetDocumentationCommentId() is { Length: > 0 } id
        && other.GetProject(edit.Before.GetProject(edit.Symbol.ContainingAssembly, cancellationToken)?.Id) is { } project
        && await LinkedSymbols.DeclaredAsync(project, id, cancellationToken).ConfigureAwait(false) is { } twin
            ? await edit.Rewrite(other, twin).ConfigureAwait(false)
            : null;

    private static async Task<LinkedEdit> JoinedAsync(Join join, CancellationToken cancellationToken)
    {
        var solution = join.Loaded.Solution;
        List<DocumentId> changed = [.. join.Loaded.Changed];

        foreach (var path in join.Other.Paths)
        {
            var twins = LinkedEdits.Twins(join.Before, join.Loaded.Solution, path);

            if (await MergedAsync(join, twins, cancellationToken).ConfigureAwait(false) is not { } merged)
                continue;

            foreach (var twin in twins)
                solution = solution.WithDocumentText(twin, merged);

            changed.AddRange([.. twins.Except(changed)]);
        }

        return new(solution, [.. changed]);
    }

    private static async Task<SourceText?> MergedAsync(Join join, DocumentId[] twins, CancellationToken cancellationToken)
    {
        var originals = await LinkedEdits.TextsAsync(join.Before, twins, cancellationToken).ConfigureAwait(false);
        List<TextChange[]> edits = [with(twins.Length * 2)];
        List<SyntaxNode> roots = [with(twins.Length)];

        foreach (var twin in twins)
        {
            roots.Add((await join.Before.GetDocument(twin)!.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!);
            edits.Add(await ChangesAsync(join.Before, join.Loaded.Solution, twin, cancellationToken).ConfigureAwait(false));
        }

        foreach (var twin in twins)
            edits.Add(Array.FindAll(await ChangesAsync(join.Other.Solution, join.Rewritten, twin, cancellationToken).ConfigureAwait(false), change => roots.TrueForAll(root => Inactive(root, change.Span))));

        return LinkedEdits.AllEqual(originals) && edits.Skip(twins.Length).Any(static hidden => hidden is not []) ? LinkedEdits.Merged(originals[0], edits) : null;
    }

    private static async Task<TextChange[]> ChangesAsync(Solution before, Solution after, DocumentId id, CancellationToken cancellationToken) =>
        [.. await after.GetDocument(id)!.GetTextChangesAsync(before.GetDocument(id)!, cancellationToken).ConfigureAwait(false)];

    private static bool Inactive(SyntaxNode root, TextSpan span) =>
        root.FindTrivia(span.Start) is var trivia && trivia.IsKind(SyntaxKind.DisabledTextTrivia) && trivia.Span.Contains(span);

    private static async Task<bool> ProvenAsync(OtherBuild other, LinkedEdit joined, string name, CancellationToken cancellationToken)
    {
        var edited = other.Solution;

        foreach (var id in joined.Changed)
            edited = edited.WithDocumentText(id, await joined.Solution.GetDocument(id)!.GetTextAsync(cancellationToken).ConfigureAwait(false));

        foreach (var project in joined.Changed.Select(static id => id.ProjectId).Distinct())
        {
            if (await ErrorsAsync(edited, project, cancellationToken).ConfigureAwait(false) > await ErrorsAsync(other.Solution, project, cancellationToken).ConfigureAwait(false))
                return false;
        }

        return await ReachedMembers.KeptAsync(new(other.Solution, edited, name), joined.Changed, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> ErrorsAsync(Solution solution, ProjectId id, CancellationToken cancellationToken) =>
        await solution.GetProject(id)!.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is { } compilation
            ? compilation.GetDiagnostics(cancellationToken).Count(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error)
            : 0;

    private readonly record struct Join(Solution Before, LinkedEdit Loaded, OtherBuild Other, Solution Rewritten);
}
