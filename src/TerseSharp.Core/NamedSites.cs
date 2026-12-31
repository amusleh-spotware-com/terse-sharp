using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal static class NamedSites
{
    public static async Task<string[]> NamesAsync(SolutionChange change, string tool, CancellationToken cancellationToken)
    {
        List<DeclaredShape> arrived = [];

        foreach (var id in change.Changed)
        {
            var original = await RootsAsync(change.Before.GetDocument(id), cancellationToken).ConfigureAwait(false);
            var edited = await RootsAsync(change.After.GetDocument(id), cancellationToken).ConfigureAwait(false);

            arrived.AddRange(AlteredNames.Under(tool, edited, original));
        }

        return [.. arrived.Select(static declared => declared.Name).Where(static name => !NamelessUses.IsNameless(name)).Distinct(StringComparer.Ordinal)];
    }

    public static async Task<DocumentId[]> HoldersAsync(SolutionChange change, string[] names, CancellationToken cancellationToken)
    {
        List<DocumentId> holders = [];

        foreach (var id in EditGate.Dependents(change.Before, change.Changed))
        {
            if (await HolderAsync(change.Before.GetProject(id), names, cancellationToken).ConfigureAwait(false) is { } holder)
                holders.Add(holder);
        }

        return [.. holders];
    }

    public static async Task<EditedSite[]> OfAsync(SolutionChange other, DocumentId[] reached, string[] names, CancellationToken cancellationToken)
    {
        List<EditedSite> sites = [];

        foreach (var document in reached.Select(static id => id.ProjectId).Distinct().SelectMany(id => other.Before.GetProject(id)?.Documents ?? []))
        {
            if (await HoldsAsync(document, names, cancellationToken).ConfigureAwait(false))
                sites.AddRange(await WithinAsync(document, other.After.GetDocument(document.Id), names, cancellationToken).ConfigureAwait(false));
        }

        return [.. sites];
    }

    private static async Task<SyntaxNode[]> RootsAsync(Document? document, CancellationToken cancellationToken) =>
        document is not null && await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } root ? [root] : [];

    private static async Task<DocumentId?> HolderAsync(Project? project, string[] names, CancellationToken cancellationToken)
    {
        foreach (var document in project?.Documents ?? [])
        {
            if (await HoldsAsync(document, names, cancellationToken).ConfigureAwait(false))
                return document.Id;
        }

        return null;
    }

    private static async Task<bool> HoldsAsync(Document document, string[] names, CancellationToken cancellationToken)
    {
        var text = (await document.GetTextAsync(cancellationToken).ConfigureAwait(false)).ToString();

        return Array.Exists(names, name => text.Contains(name, StringComparison.Ordinal));
    }

    internal static async Task<IEnumerable<EditedSite>> WithinAsync(Document before, Document? after, string[] names, CancellationToken cancellationToken)
    {
        if (after is null || await before.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
            return [];

        TextChange[] edits = [.. await after.GetTextChangesAsync(before, cancellationToken).ConfigureAwait(false)];

        return root.DescendantNodes()
            .OfType<SimpleNameSyntax>()
            .Where(name => names.Contains(name.Identifier.ValueText, StringComparer.Ordinal))
            .Select(name => new EditedSite(before.Id, name.Identifier.Span.End, EditedSites.Moved(edits, name.Identifier.Span.End)));
    }
}
