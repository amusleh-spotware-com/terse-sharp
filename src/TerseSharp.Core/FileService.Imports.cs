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

    public static async Task<FileWrite[]> ImportedPlanAsync(LoadedWorkspace workspace, FileWrite[] files, CancellationToken cancellationToken)
    {
        string[] usings = [.. files.SelectMany(static file => file.Plan?.Usings ?? []).Distinct(StringComparer.Ordinal)];

        if (usings is [])
            return files;

        var request = default(EditRequest) with { Usings = usings };
        var whole = await WithImportsAsync(workspace, files, request, cancellationToken).ConfigureAwait(false);

        if (files.Length < 2)
            return whole;

        List<PendingWrite> pending = [.. whole.Select(file => Pending(workspace, file.Path, Path.GetFullPath(file.Path, workspace.Root), string.Empty, file.Content))];
        var unneeded = await UnneededAsync(workspace, pending, request, cancellationToken).ConfigureAwait(false);

        return await WithImportsAsync(workspace, files, request with { Unneeded = unneeded }, cancellationToken).ConfigureAwait(false);
    }

    private static Task<FileWrite[]> WithImportsAsync(LoadedWorkspace workspace, FileWrite[] files, EditRequest request, CancellationToken cancellationToken) =>
        Task.WhenAll(files.Select(async file => file with { Content = await ImportedAsync(workspace, file.Path, file.Content, request with { Usings = file.Plan?.Usings }, cancellationToken).ConfigureAwait(false) }));

    private static FileWrite Imported(FileWrite file, IReadOnlyList<string> usings) =>
        SourceFile.IsCSharp(file.Path) ? file with { Content = WriteRetry.WithUsings(file.Content, usings) } : file;
}
