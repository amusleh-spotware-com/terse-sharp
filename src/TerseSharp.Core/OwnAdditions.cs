using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal sealed record OwnAdditions(Solution Origin, AddedSource[] Added, (DocumentId Id, SourceText Text)[] Changed)
{
    public static OwnAdditions? Between(Solution origin, Solution target)
    {
        ProjectChanges[] changes = [.. target.GetChanges(origin).GetProjectChanges()];
        DocumentId[] added = [.. changes.SelectMany(static change => change.GetAddedDocuments())];
        DocumentId[] changed = [.. changes.SelectMany(static change => change.GetChangedDocuments())];
        var known = new OwnAdditions(
            origin,
            [.. added.Select(id => AddedSource.From(target.GetDocument(id))).OfType<AddedSource>()],
            [.. changed.SelectMany(id => TextOf(target, id))]);

        return known.Added.Length == added.Length && known.Changed.Length == changed.Length ? known : null;
    }

    public bool IsOvertakenIn(Solution current) =>
        !ReferenceEquals(current, Origin) && Array.Exists(Changed, change => !IsSameText(Origin.GetDocument(change.Id), current.GetDocument(change.Id)));

    private static bool IsSameText(Document? before, Document? now) =>
        Held(before) is { } held && Held(now) is { } text && held.ContentEquals(text);

    private static SourceText? Held(Document? document) => document is not null && document.TryGetText(out var text) ? text : null;

    public Solution LandedIn(Workspace workspace)
    {
        AddedSource[] files = [.. Added.DistinctBy(static source => source.Path, PathBoundary.Comparer)];
        string[] fresh = [.. files.Select(static source => source.Path).Where(static path => !File.Exists(path))];

        try
        {
            Array.ForEach(files, static source => source.Write());
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Array.ForEach(fresh, File.Delete);

            throw;
        }

        Array.ForEach(Added, source => Take(workspace, source.Info));

        return Changed.Aggregate(workspace.CurrentSolution, static (solution, change) => solution.WithDocumentText(change.Id, change.Text));
    }

    private static IEnumerable<(DocumentId Id, SourceText Text)> TextOf(Solution target, DocumentId id) =>
        target.GetDocument(id) is { } document && document.TryGetText(out var text) ? [(id, text)] : [];

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OnDocumentAdded")]
    private static extern void Take(Workspace workspace, DocumentInfo document);
}
