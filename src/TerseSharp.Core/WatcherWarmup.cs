namespace TerseSharp.Core;

internal static class WatcherWarmup
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(5);
    private static readonly Lazy<Task> Warmed = new(static () => Task.Run(DeliverOneAsync));

    public static Task OnceAsync() => Warmed.Value;

    internal static async Task<bool> DeliverOneAsync()
    {
        try
        {
            var root = Directory.CreateTempSubdirectory("terse-watch-").FullName;

            try
            {
                return await DeliveredAsync(root).ConfigureAwait(false);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static async Task<bool> DeliveredAsync(string root)
    {
        using var sync = new WorkspaceSync(root, default);
        using var watcher = WorkspaceWatcher.Create(root, [], sync, enabled: true);
        using var limit = new CancellationTokenSource(Limit);

        await File.WriteAllTextAsync(Path.Combine(root, "Probe.cs"), string.Empty, CancellationToken.None).ConfigureAwait(false);

        while (sync is { State: WatchState.Active, PendingCount: 0 } && !limit.IsCancellationRequested)
            await Task.Delay(Pause, CancellationToken.None).ConfigureAwait(false);

        return sync.PendingCount > 0;
    }
}
