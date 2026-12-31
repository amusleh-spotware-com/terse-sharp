using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal sealed record OwnChanges(Solution Origin, AddedSource[] Added, ChangedSource[] Changed)
{
    public string[] Paths => [.. Changed.Select(static source => source.Path).Concat(Added.Select(static source => source.Path)).Distinct(PathBoundary.Comparer)];

    public static OwnChanges? Between(Solution origin, Solution target)
    {
        ProjectChanges[] changes = [.. target.GetChanges(origin).GetProjectChanges()];
        DocumentId[] ids = [.. changes.SelectMany(static change => change.GetAddedDocuments())];
        DocumentId[] edited = [.. changes.SelectMany(static change => change.GetChangedDocuments())];
        AddedSource[] added = [.. ids.Select(id => AddedSource.From(target.GetDocument(id))).OfType<AddedSource>()];
        ChangedSource[] changed = [.. edited.Select(id => ChangedSource.Between(origin.GetDocument(id), target.GetDocument(id))).OfType<ChangedSource>()];

        return added.Length == ids.Length && changed.Length == edited.Length ? new(origin, added, [.. changed.Where(static source => !source.IsSame)]) : null;
    }

    public bool IsOvertakenIn(Solution current) =>
        !ReferenceEquals(current, Origin) && Array.Exists(Changed, source => source.IsOvertakenIn(current));

    public void LandIn(Workspace workspace, ReservedFiles files)
    {
        Written(files);
        Array.ForEach(Added, source => TakeAdded(workspace, source.Info));
        Array.ForEach(Changed, source => TakeText(workspace, source.Id, source.Text, PreservationMode.PreserveValue));
    }

    private void Written(ReservedFiles files)
    {
        AddedSource[] created = [.. Added.DistinctBy(static source => source.Path, PathBoundary.Comparer)];
        string[] fresh = [.. created.Select(static source => source.Path).Where(static path => !File.Exists(path))];

        try
        {
            foreach (var source in created)
            {
                Directory.CreateDirectory(source.Folder);
                files.Write(source.Path, source.Text, source.Text.Encoding ?? Encoding.UTF8);
            }

            foreach (var source in Changed.DistinctBy(static source => source.Path, PathBoundary.Comparer))
                files.Write(source.Path, source.Text, source.Encoding);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Array.ForEach(fresh, File.Delete);
            Array.ForEach(Changed, source => source.PutBackIn(files));

            throw;
        }
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OnDocumentAdded")]
    private static extern void TakeAdded(Workspace workspace, DocumentInfo document);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OnDocumentTextChanged")]
    private static extern void TakeText(Workspace workspace, DocumentId id, SourceText text, PreservationMode mode);
}
