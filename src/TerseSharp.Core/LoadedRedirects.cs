using Microsoft.CodeAnalysis;
using TerseSharp.Core.Impact;

namespace TerseSharp.Core;

internal static class LoadedRedirects
{
    private const string Unproven = "NOTE the loaded build was not checked for lines that reach another member after this edit: it took over 5 s";

    public static async Task<string?> EditNoteAsync(LoadedWorkspace workspace, SolutionChange change, string tool, CancellationToken cancellationToken)
    {
        if (tool is not ("rename_symbol" or "change_signature") || !change.Changed.All(id => IsKept(change, id)))
            return null;

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        budget.CancelAfter(ConfigurationBuilds.Budget);

        try
        {
            return Described(await FoundAsync(workspace, change, tool, budget.Token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Unproven;
        }
    }

    private static bool IsKept(SolutionChange change, DocumentId id) =>
        change.Before.GetDocument(id) is not null && change.After.GetDocument(id) is not null;

    private static string? Described(Redirect[] found) => found is []
        ? null
        : string.Create(CultureInfo.InvariantCulture, $"WARNING {found.Length} line(s) reach another member after this edit: {Redirect.Listed(found)}");

    private static async Task<Redirect[]> FoundAsync(LoadedWorkspace workspace, SolutionChange change, string tool, CancellationToken cancellationToken)
    {
        var names = await NamedSites.NamesAsync(change, tool, cancellationToken).ConfigureAwait(false);
        var edited = await EditedSites.OfAsync(change, cancellationToken).ConfigureAwait(false);
        var pass = new RedirectPass(change, names, edited.ToLookup(static site => site.Document));
        DocumentId[] documents = [.. change.Changed.Union(await HoldersAsync(workspace, change, names, cancellationToken).ConfigureAwait(false))];
        var found = new Redirect[documents.Length][];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, documents.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) => found[index] = await pass.InAsync(documents[index], token).ConfigureAwait(false)).ConfigureAwait(false);

        return [.. found.SelectMany(static redirects => redirects).DistinctBy(static redirect => redirect.Place, StringComparer.Ordinal)];
    }

    private static async Task<DocumentId[]> HoldersAsync(LoadedWorkspace workspace, SolutionChange change, string[] names, CancellationToken cancellationToken)
    {
        if (names is [])
            return [];

        var words = await workspace.Indexes.Words.OfAsync(change.After, cancellationToken).ConfigureAwait(false);
        var wanted = words.Table.Named(names);
        var compiled = EditGate.Dependents(change.Before, change.Changed).Where(id => change.After.GetProject(id)?.Realized() is not null);

        return [.. change.Changed.Select(static id => id.ProjectId).Union(compiled).SelectMany(id => words.Holding(id, wanted))];
    }

    private readonly record struct RedirectPass(SolutionChange Change, string[] Names, ILookup<DocumentId, EditedSite> Edited)
    {
        public async Task<Redirect[]> InAsync(DocumentId id, CancellationToken cancellationToken)
        {
            if (Change.Before.GetDocument(id) is not { } before || Change.After.GetDocument(id) is not { } after)
                return [];

            var named = await NamedSites.WithinAsync(before, after, Names, cancellationToken).ConfigureAwait(false);
            EditedSite[] sites = [.. Edited[id].Union(named).OrderBy(static site => site.Before)];

            return sites is [] ? [] : await MovedAsync(sites, before, after, cancellationToken).ConfigureAwait(false);
        }

        private async Task<Redirect[]> MovedAsync(EditedSite[] sites, Document before, Document after, CancellationToken cancellationToken)
        {
            var original = await BoundFile.OfAsync(before, cancellationToken).ConfigureAwait(false);
            var edited = await BoundFile.OfAsync(after, cancellationToken).ConfigureAwait(false);
            List<Redirect> found = [];

            foreach (var site in sites)
            {
                var reached = original?.Reached(site.Before, cancellationToken);

                if (edited?.Reached(site.After, cancellationToken) is { } now && Redirect.IsMoved(reached, now, cancellationToken))
                    found.Add(new(await Redirect.PlaceAsync(Change, site, cancellationToken).ConfigureAwait(false), Redirect.Described(reached, now)));
            }

            return [.. found];
        }
    }

    private readonly record struct BoundFile(SyntaxNode Root, SemanticModel Model)
    {
        public static async Task<BoundFile?> OfAsync(Document document, CancellationToken cancellationToken) =>
            await document.ModelAsync(cancellationToken).ConfigureAwait(false) is { } model
                ? new(await model.SyntaxTree.GetRootAsync(cancellationToken).ConfigureAwait(false), model)
                : null;

        public ISymbol? Reached(int end, CancellationToken cancellationToken) =>
            EditedSites.NodeEnding(Root, end) is { } node ? Model.GetSymbolInfo(node, cancellationToken).Symbol?.OriginalDefinition : null;
    }
}
