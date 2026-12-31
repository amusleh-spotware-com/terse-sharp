namespace TerseSharp.Core;

public sealed partial class WorkspaceSync
{
    private async Task SettledAsync(LoadedWorkspace workspace, string[] paths, List<string> changed, HashSet<ChangeKind> kinds, CancellationToken cancellationToken)
    {
        Settle(workspace, paths, changed, kinds);

        foreach (var path in paths.Where(static path => RazorDocument.IsRazor(path)))
        {
            if (Reloading)
                return;

            await TakeOverAsync(workspace, path, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task TakeOverAsync(LoadedWorkspace workspace, string path, CancellationToken cancellationToken)
    {
        var stamp = FileStamp.Of(path);

        if (stamp == FileStamp.Missing)
        {
            Forsake(workspace, path);

            return;
        }

        try
        {
            await MarkupFork.RefreshAsync(workspace, path, cancellationToken).ConfigureAwait(false);
            stamps[path] = stamp;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            Requeue(path);
        }
    }

    private void Forsake(LoadedWorkspace workspace, string path)
    {
        if (MarkupFork.Holds(workspace.Solution, path))
            Rebuild();
    }
}
