using System.Text;

namespace TerseSharp.Core;

internal static class KeyHolders
{
    public static async Task<string[]> FilesAsync(WorkspaceIndexes indexes, string key, CancellationToken cancellationToken)
    {
        var proves = indexes.ProvesContent;
        var files = Unproven(indexes, proves && Ascii.IsValid(key) ? SearchNeed.Of([key], regex: false) : null, cancellationToken);

        if (proves && !indexes.ProvesContent)
            files = Unproven(indexes, null, cancellationToken);

        if (Ascii.IsValid(key))
            files = await HoldingAsync(files, Encoding.ASCII.GetBytes(key), cancellationToken).ConfigureAwait(false);

        return WalkOrder.Of(files);
    }

    private static WorkspacePath[] Unproven(WorkspaceIndexes indexes, SearchNeed? need, CancellationToken cancellationToken)
    {
        var index = indexes.Paths();
        var watch = need is null ? null : indexes.Watch();

        return PathSweep.Over(index, (in path) => ResxUsageService.IsScannable(path.FullPath.AsSpan()) && !IsWithout(path, need, watch), cancellationToken);
    }

    private static bool IsWithout(in WorkspacePath path, SearchNeed? need, ContentWatch? watch) =>
        need is { } wanted && path.Slot is { Current.IsBlank: false } slot && slot.ProvesAbsence(path.FullPath, wanted, watch);

    private static async Task<WorkspacePath[]> HoldingAsync(WorkspacePath[] files, byte[] key, CancellationToken cancellationToken)
    {
        var holds = new bool[files.Length];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, files.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) => holds[index] = await HoldsAsync(files[index].FullPath, key, token).ConfigureAwait(false)).ConfigureAwait(false);

        return [.. files.Where((_, index) => holds[index])];
    }

    private static async ValueTask<bool> HoldsAsync(string path, byte[] key, CancellationToken cancellationToken)
    {
        try
        {
            using var content = await PooledBytes.ReadAsync(path, cancellationToken).ConfigureAwait(false);

            return ByteOrderMark.Detect(content.Span).CodeUnit > 1 || content.Span.IndexOf(key) >= 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
