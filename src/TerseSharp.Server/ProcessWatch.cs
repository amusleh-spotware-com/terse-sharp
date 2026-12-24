using System.Collections.Immutable;
using System.Diagnostics;

namespace TerseSharp.Server;

internal sealed class ProcessWatch : IAsyncDisposable
{
    private readonly CancellationTokenSource ended = new();
    private readonly Task<Dictionary<int, DateTime>> watching;

    public ProcessWatch(Process root) => watching = ProcessLineage.WatchAsync(root, ended.Token);

    public async Task<ImmutableArray<TrackedProcess>> SeenAsync() => ProcessLineage.Listed(await EndedAsync().ConfigureAwait(false));

    public async Task<ImmutableArray<TrackedProcess>> LatestAsync()
    {
        var known = await EndedAsync().ConfigureAwait(false);

        await ProcessLineage.ExtendAsync(known).ConfigureAwait(false);

        return ProcessLineage.Listed(known);
    }

    public async ValueTask DisposeAsync()
    {
        await EndedAsync().ConfigureAwait(false);
        ended.Dispose();
    }

    private async Task<Dictionary<int, DateTime>> EndedAsync()
    {
        await ended.CancelAsync().ConfigureAwait(false);

        return await watching.ConfigureAwait(false);
    }
}
