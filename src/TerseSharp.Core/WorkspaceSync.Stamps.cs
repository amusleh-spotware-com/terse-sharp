namespace TerseSharp.Core;

public sealed partial class WorkspaceSync
{
    private bool IsWrittenSinceTheLoad(string full)
    {
        var started = Volatile.Read(ref loadStartedTicks);
        var written = Math.Max(File.GetCreationTimeUtc(full).Ticks, FileStamp.Of(full).Ticks);

        return started > 0 && written >= started && written <= TimeProvider.System.GetUtcNow().UtcTicks;
    }

    private async Task<bool> StampedAsync(LoadedWorkspace workspace, LoadedWorkspace.DocumentRevision document, string path, CancellationToken cancellationToken)
    {
        FileStamp? recorded = stamps.TryGetValue(path, out var known) ? known : null;
        var stamp = FileStamp.Of(path);

        if (recorded == stamp)
            return true;

        if (stamp == FileStamp.Missing || absorbing.ContainsKey(path) || !await IsHeldAsync(workspace, document, path, cancellationToken).ConfigureAwait(false))
            return false;

        return recorded is { } previous ? stamps.TryUpdate(path, stamp, previous) : stamps.TryAdd(path, stamp);
    }

    private static async Task<bool> IsHeldAsync(LoadedWorkspace workspace, LoadedWorkspace.DocumentRevision document, string path, CancellationToken cancellationToken)
    {
        var held = workspace.Solution.GetDocument(document.Id) is { } current
            ? await current.GetTextAsync(cancellationToken).ConfigureAwait(false)
            : document.Text;

        return string.Equals(await EncodedFile.TextAsync(path, cancellationToken).ConfigureAwait(false), held.ToString(), StringComparison.Ordinal);
    }
}
