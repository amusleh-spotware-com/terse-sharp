using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class ReachedSources
{
    public static async Task<Document[]> ConditionalAsync(OmittedScope scope, CancellationToken cancellationToken)
    {
        var reach = scope.Reach;
        var words = await scope.Workspace.Indexes.Words.OfAsync(scope.Edited, cancellationToken).ConfigureAwait(false);
        var wanted = reach.Wanted(words.Table);

        return
        [
            .. reach.Projects
                .SelectMany(project => words.Conditional(project.Id, wanted).Select(project.GetDocument))
                .OfType<Document>()
                .Where(document => reach.Reaches(document) && !GeneratedCode.IsBuildOutput(scope.Workspace.Root, document))
                .DistinctBy(static document => document.FilePath, PathBoundary.Comparer),
        ];
    }
}

internal static class InactiveReferences
{
    public static async Task<string?> LookupNoteAsync(LoadedWorkspace workspace, ISymbol symbol, string? half, CancellationToken cancellationToken) => await SearchNoteAsync(
        workspace,
        await UnwrittenSymbols.ConfirmedAsync(InactiveReach.Of(workspace.Solution, symbol, half), symbol, workspace.Solution, cancellationToken).ConfigureAwait(false),
        cancellationToken).ConfigureAwait(false);

    public static Task<InactiveSite[]> SitesAsync(LoadedWorkspace workspace, Solution solution, ISymbol symbol, CancellationToken cancellationToken) =>
        FindAsync(workspace, solution, InactiveReach.Of(solution, symbol, null) with { Shapes = [] }, cancellationToken);

    public static async Task<string?> EditNoteAsync(LoadedWorkspace workspace, SolutionChange change, string tool, CancellationToken cancellationToken)
    {
        var before = await RootsAsync(change.Before, change.Changed, cancellationToken).ConfigureAwait(false);
        var after = await RootsAsync(change.After, change.Changed, cancellationToken).ConfigureAwait(false);
        var altered = AlteredNames.Under(tool, before, after);

        if (altered is [])
            return null;

        var altering = await UnwrittenSymbols.ConfirmedAsync(InactiveReach.Of(change, altered), change, altered, cancellationToken).ConfigureAwait(false);
        var reach = tool is "rename_symbol" ? altering with { Shapes = [] } : altering;
        var sites = await FindAsync(workspace, change.After, reach, cancellationToken).ConfigureAwait(false);

        var warning = InactiveSite.EditWarning(await UntouchedAsync(change, sites, cancellationToken).ConfigureAwait(false));

        return await UnwrittenUses.NotedAsync(
            NamedLines.Joined(warning, await OmittedFiles.EditNoteAsync(new(workspace, change.After, reach), cancellationToken).ConfigureAwait(false)),
            new(workspace, change.After, reach),
            cancellationToken).ConfigureAwait(false);
    }

    public static async Task<string?> SearchNoteAsync(LoadedWorkspace workspace, InactiveReach reach, CancellationToken cancellationToken)
    {
        var scope = new OmittedScope(workspace, workspace.Solution, reach);
        var hidden = InactiveSite.LookupNote(await FindAsync(workspace, workspace.Solution, reach, cancellationToken).ConfigureAwait(false));
        var omitted = await OmittedFiles.LookupNoteAsync(scope, cancellationToken).ConfigureAwait(false);

        return await UnwrittenUses.NotedAsync(NamedLines.Joined(hidden, omitted), scope, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<SyntaxNode[]> RootsAsync(Solution solution, IReadOnlyList<DocumentId> documents, CancellationToken cancellationToken)
    {
        List<SyntaxNode> roots = [with(documents.Count)];

        foreach (var id in documents)
        {
            if (solution.GetDocument(id) is { } document && await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } root)
                roots.Add(root);
        }

        return [.. roots];
    }

    private static async Task<InactiveSite[]> UntouchedAsync(SolutionChange change, InactiveSite[] sites, CancellationToken cancellationToken)
    {
        List<InactiveSite> kept = [with(sites.Length)];

        foreach (var site in sites)
        {
            if (await HeldBeforeAsync(change, site, cancellationToken).ConfigureAwait(false))
                kept.Add(site);
        }

        return [.. kept];
    }

    private static async Task<bool> HeldBeforeAsync(SolutionChange change, InactiveSite site, CancellationToken cancellationToken)
    {
        if (change.Before.GetDocument(site.Document) is not { } before || change.After.GetDocument(site.Document) is not { } after)
            return false;

        var landed = await after.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var original = await before.GetTextAsync(cancellationToken).ConfigureAwait(false);

        return landed.ContentEquals(original) || original.ToString().Contains(landed.Lines[site.Line - 1].ToString(), StringComparison.Ordinal);
    }

    private static async Task<InactiveSite[]> FindAsync(LoadedWorkspace workspace, Solution solution, InactiveReach reach, CancellationToken cancellationToken)
    {
        if (reach.IsEmpty)
            return [];

        var found = new ConcurrentBag<InactiveSite>();

        await Parallel.ForEachAsync(
            await ReachedSources.ConditionalAsync(new(workspace, solution, reach), cancellationToken).ConfigureAwait(false),
            ParallelWork.Options(cancellationToken),
            async (document, token) =>
            {
                foreach (var name in await InactiveEverywhereAsync(workspace.Indexes.Inactive, solution, document, reach, token).ConfigureAwait(false))
                    found.Add(new InactiveSite(document.Id, PositionFormat.Relative(workspace.Root, document.FilePath), name.Line, name.Name, Builds(solution, document)));
            }).ConfigureAwait(false);

        return
        [
            .. found
                .OrderBy(static site => NamelessUses.IsNameless(site.Name))
                .DistinctBy(static site => (site.Path, site.Line))
                .OrderBy(static site => site.Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(static site => site.Line),
        ];
    }

    internal static async Task<InactiveName[]> InactiveEverywhereAsync(InactiveIndex index, Solution solution, Document document, InactiveReach reach, CancellationToken cancellationToken)
    {
        InactiveName[] names = [.. (await index.NamesAsync(document, cancellationToken).ConfigureAwait(false)).Where(reach.Holds)];

        foreach (var id in solution.GetDocumentIdsWithFilePath(document.FilePath))
        {
            if (names is [])
                return names;

            if (id != document.Id && solution.GetDocument(id) is { } twin)
                names = [.. names.Intersect(await index.NamesAsync(twin, cancellationToken).ConfigureAwait(false))];
        }

        return names;
    }

    private static string Builds(Solution solution, Document document) => string.Join(
        ", ",
        solution.GetDocumentIdsWithFilePath(document.FilePath)
            .Select(id => LoadedBuild.Describe(solution.GetProject(id.ProjectId)?.ParseOptions))
            .Where(static build => build.Length > 0)
            .Distinct(StringComparer.Ordinal));
}
