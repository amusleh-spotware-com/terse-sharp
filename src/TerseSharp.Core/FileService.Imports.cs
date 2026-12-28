namespace TerseSharp.Core;

public static partial class FileService
{
    public static async Task<FileWrite[]> ImportedManyAsync(
        LoadedWorkspace workspace,
        FileWrite[] files,
        IReadOnlyList<string> usings,
        CancellationToken cancellationToken)
    {
        var imported = Array.ConvertAll(files, file => Imported(file, usings));

        if (files.Length < 2 || usings.Count is 0)
            return imported;

        List<PendingWrite> pending = [.. imported.Select(file => Pending(workspace, file.Path, Path.GetFullPath(file.Path, workspace.Root), string.Empty, file.Content))];
        var request = default(EditRequest) with { Usings = usings };
        var pruned = request with { Unneeded = await UnneededAsync(workspace, pending, request, cancellationToken).ConfigureAwait(false) };

        return Array.ConvertAll(files, file => Imported(file, Needed(usings, pruned, file.Path)));
    }

    private static FileWrite Imported(FileWrite file, IReadOnlyList<string> usings) =>
        SourceFile.IsCSharp(file.Path) ? file with { Content = WriteRetry.WithUsings(file.Content, usings) } : file;
}
