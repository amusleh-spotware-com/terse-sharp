using ModelContextProtocol.Server;

namespace TerseSharp.Server;

internal sealed class LiveRecord(string home) : IDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);

    private WorkspaceRegistry? followed;
    private LiveServer? recorded;
    private int announced;

    public void Dispose() => gate.Dispose();

    public McpRequestHandler<TRequest, TResult> Announcing<TRequest, TResult>(McpRequestHandler<TRequest, TResult> next) => async (request, cancellationToken) =>
    {
        if (Interlocked.Exchange(ref announced, 1) is 0)
            await AnnouncedOnceAsync().ConfigureAwait(false);

        return await next(request, cancellationToken).ConfigureAwait(false);
    };

    public void Follow(WorkspaceRegistry registry) => _ = FollowedAsync(registry, CancellationToken.None);

    public Task RetireAsync(CancellationToken cancellationToken) => AloneAsync(() =>
    {
        recorded = null;
        ServerRecords.Delete(ServerRecords.PathOf(home, Environment.ProcessId));

        return Task.FromResult(true);
    }, cancellationToken);

    internal Task<bool> AnnouncedAsync(IReadOnlyList<ServerProcess> peers, CancellationToken cancellationToken) => AloneAsync(async () =>
    {
        var server = await ServerRecords.StampedAsync(ServerPresence.Current(), cancellationToken).ConfigureAwait(false);
        var isWritten = await ServerPresence.AnnounceAsync(home, Holding(server), peers, cancellationToken).ConfigureAwait(false);

        recorded = isWritten ? server : null;

        return isWritten;
    }, cancellationToken);

    internal Task<bool> FollowedAsync(WorkspaceRegistry registry, CancellationToken cancellationToken)
    {
        Volatile.Write(ref followed, registry);

        return AloneAsync(async () => recorded is { } server && await ServerRecords.WriteAsync(home, Holding(server), cancellationToken).ConfigureAwait(false), cancellationToken);
    }

    private async Task AnnouncedOnceAsync()
    {
        if (!await AnnouncedAsync(ServerPresence.Peers(), CancellationToken.None).ConfigureAwait(false))
            Volatile.Write(ref announced, 0);
    }

    private async Task<bool> AloneAsync(Func<Task<bool>> work, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            return await work().ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    private LiveServer Holding(LiveServer server) => server with
    {
        Loaded = [.. (Volatile.Read(ref followed)?.All() ?? []).Select(static workspace => new LoadedRoot(workspace.Root, workspace.Load.DocumentCount))],
    };
}
