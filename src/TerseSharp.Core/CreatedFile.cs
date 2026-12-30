using System.Text;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct CreatedFile(string FullPath, string Written, bool Listed)
{
    public static async Task<CreatedFile[]> ReadAsync(Solution before, Solution after, IReadOnlyList<DocumentId> changed, CancellationToken cancellationToken)
    {
        List<CreatedFile> created = [];

        foreach (var id in changed)
        {
            if (before.GetDocument(id) is null && after.GetDocument(id) is { FilePath: { } path } document)
                created.Add(new(path, (await document.GetTextAsync(cancellationToken).ConfigureAwait(false)).ToString(), IsListed(document.Project)));
        }

        return [.. created.DistinctBy(static file => file.FullPath, PathBoundary.Comparer)];
    }

    private static bool IsListed(Project project) => project.FilePath is { } path && !ProjectGlobs.Memoized(path);

    public static async Task<string?> MovedAsync(IReadOnlyList<CreatedFile> created, CancellationToken cancellationToken)
    {
        foreach (var file in created)
        {
            if (File.Exists(file.FullPath) && !string.Equals(await EncodedFile.TextAsync(file.FullPath, cancellationToken).ConfigureAwait(false), file.Written, StringComparison.Ordinal))
                return file.FullPath;
        }

        return null;
    }

    public static Solution Without(Solution solution, IReadOnlyList<CreatedFile> created) =>
        solution.RemoveDocuments([.. created.Where(static file => !file.Listed).SelectMany(file => solution.GetDocumentIdsWithFilePath(file.FullPath))]);

    public static async Task<string> RetiredAsync(string root, IReadOnlyList<CreatedFile> created, CancellationToken cancellationToken)
    {
        var told = new StringBuilder();

        foreach (var file in created.Where(static file => File.Exists(file.FullPath)))
        {
            var kept = file.Listed
                ? "its project file lists it by name; delete it with write_text delete=true and take the item out"
                : await FileRetirement.DeleteAsync(file.FullPath, cancellationToken).ConfigureAwait(false);

            told.Append(kept is null ? "\ndeleted  " : "\nWARNING kept  ")
                .Append(PositionFormat.Relative(root, file.FullPath))
                .Append(" - the edit had created it")
                .Append(kept is null ? string.Empty : ", but " + kept);
        }

        return told.ToString();
    }
}
