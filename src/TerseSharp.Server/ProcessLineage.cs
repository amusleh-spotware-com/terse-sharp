using System.Collections.Immutable;
using System.Diagnostics;

namespace TerseSharp.Server;

internal static class ProcessLineage
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    public static async Task<Dictionary<int, DateTime>> WatchAsync(Process root, CancellationToken ended)
    {
        Dictionary<int, DateTime> known = TrackedProcess.Identify(root) is { } first ? new() { [first.Id] = first.Started } : [];

        await NextAsync(ended).ConfigureAwait(false);

        while (!ended.IsCancellationRequested)
        {
            await ExtendAsync(known).ConfigureAwait(false);
            await NextAsync(ended).ConfigureAwait(false);
        }

        return known;
    }

    public static async Task ExtendAsync(Dictionary<int, DateTime> known)
    {
        var asOf = DateTime.UtcNow;
        var children = (await ProcessTable.ReadAsync().ConfigureAwait(false)).ToLookup(static row => row.Parent, static row => row.Id);
        var pending = new Queue<TrackedProcess>(Listed(known).Where(static tracked => tracked.IsRunning));

        while (pending.TryDequeue(out var parent))
        {
            foreach (var child in Born(children[parent.Id], parent.Started, asOf).Where(child => IsNew(known, child)))
            {
                known[child.Id] = child.Started;
                pending.Enqueue(child);
            }
        }
    }

    public static ImmutableArray<TrackedProcess> Listed(Dictionary<int, DateTime> known) =>
        [.. known.Select(static entry => new TrackedProcess(entry.Key, entry.Value))];

    public static void Reap(ImmutableArray<TrackedProcess> descendants)
    {
        if (descendants.IsDefaultOrEmpty)
            return;

        foreach (var tracked in descendants)
            tracked.Stop();
    }

    private static async Task NextAsync(CancellationToken ended) =>
        await Task.Delay(Interval, ended).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

    private static bool IsNew(Dictionary<int, DateTime> known, TrackedProcess child) =>
        !known.TryGetValue(child.Id, out var started) || started != child.Started;

    private static IEnumerable<TrackedProcess> Born(IEnumerable<int> ids, DateTime after, DateTime before) =>
        ids.Select(TrackedProcess.Find).OfType<TrackedProcess>().Where(child => child.IsBornWithin(after, before));
}
