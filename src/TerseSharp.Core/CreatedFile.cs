using System.Text;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct CreatedFile(string FullPath, string Written, bool Listed)
{
    private byte[]? Replaced { get; init; }

    private bool IsGone => !Listed && (Replaced is not null || !File.Exists(FullPath));

    public static async Task<CreatedFile[]> ReadAsync(Solution before, Solution after, IReadOnlyList<DocumentId> changed, CancellationToken cancellationToken)
    {
        List<CreatedFile> created = [];

        foreach (var id in changed)
        {
            if (before.GetDocument(id) is null && after.GetDocument(id) is { FilePath: { } path } document)
                created.Add(new(path, (await document.GetTextAsync(cancellationToken).ConfigureAwait(false)).ToString(), IsListed(document.Project)) { Replaced = await HeldAsync(path, cancellationToken).ConfigureAwait(false) });
        }

        return [.. created.DistinctBy(static file => file.FullPath, PathBoundary.Comparer)];
    }

    private static async Task<byte[]?> HeldAsync(string path, CancellationToken cancellationToken) =>
        File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false) : null;

    private static bool IsListed(Project project) => project.FilePath is { } path && !ProjectGlobs.Memoized(path);

    public static async Task<string?> MovedAsync(IReadOnlyList<CreatedFile> created, CancellationToken cancellationToken)
    {
        foreach (var file in created)
        {
            if (await file.IsMovedAsync(cancellationToken).ConfigureAwait(false))
                return file.FullPath;
        }

        return null;
    }

    private async Task<bool> IsMovedAsync(CancellationToken cancellationToken) =>
        File.Exists(FullPath)
        && !string.Equals(await EncodedFile.TextAsync(FullPath, cancellationToken).ConfigureAwait(false), Written, StringComparison.Ordinal)
        && !await IsBackAsync(cancellationToken).ConfigureAwait(false);

    private async Task<bool> IsBackAsync(CancellationToken cancellationToken) =>
        Replaced is { } replaced && File.Exists(FullPath) && (await File.ReadAllBytesAsync(FullPath, cancellationToken).ConfigureAwait(false)).AsSpan().SequenceEqual(replaced);

    public static Solution Without(Solution solution, IReadOnlyList<CreatedFile> created) =>
        solution.RemoveDocuments([.. created.Where(static file => file.IsGone).SelectMany(file => solution.GetDocumentIdsWithFilePath(file.FullPath))]);

    public static async Task<string> RetiredAsync(string root, IReadOnlyList<CreatedFile> created, CancellationToken cancellationToken)
    {
        var told = new StringBuilder();

        foreach (var file in created.Where(static file => file.Replaced is null && File.Exists(file.FullPath)))
            told.Append(await file.RetiredAsync(PositionFormat.Relative(root, file.FullPath), cancellationToken).ConfigureAwait(false));

        return told.ToString();
    }

    public static async Task<string> RestoredAsync(string root, IReadOnlyList<CreatedFile> created, Action<string> written, CancellationToken cancellationToken)
    {
        var told = new StringBuilder();

        foreach (var file in created)
        {
            if (file.Replaced is not { } replaced)
                continue;

            if (!await file.IsBackAsync(cancellationToken).ConfigureAwait(false))
                await AtomicWrite.BytesAsync(file.FullPath, replaced, cancellationToken).ConfigureAwait(false);

            written(file.FullPath);
            told.Append("\nrestored  ").Append(PositionFormat.Relative(root, file.FullPath)).Append(" - the edit had replaced it");
        }

        return told.ToString();
    }

    private async Task<string> RetiredAsync(string shown, CancellationToken cancellationToken)
    {
        var kept = Listed
            ? "its project file lists it by name; delete it with write_text delete=true and take the item out"
            : await FileRetirement.DeleteAsync(FullPath, cancellationToken).ConfigureAwait(false);

        return kept is null
            ? "\ndeleted  " + shown + " - the edit had created it"
            : "\nWARNING kept  " + shown + " - the edit had created it, but " + kept;
    }
}
