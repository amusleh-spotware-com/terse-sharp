using System.Collections.Concurrent;

namespace TerseSharp.Core;

internal readonly record struct ProjectLinks(string[] Sources, string[] Unread);

internal sealed class LinkMemo
{
    private Held? held;

    public ConcurrentDictionary<string, ProjectLinks> At(WorkspaceSync sync)
    {
        if (sync.State is not WatchState.Active || sync.PendingCount > 0 || sync.Reloading)
            return new(PathBoundary.Comparer);

        var now = new Moment(sync.Events, sync.Generation(ChangeKind.Files), sync.Generation(ChangeKind.Project), KnownBuilds.Evaluations);

        if (Volatile.Read(ref held) is { } known && known.At == now)
            return known.Links;

        var fresh = new Held(now, new(PathBoundary.Comparer));

        Volatile.Write(ref held, fresh);

        return fresh.Links;
    }

    private readonly record struct Moment(int Events, int Files, int Projects, int Evaluations);

    private sealed record Held(Moment At, ConcurrentDictionary<string, ProjectLinks> Links);
}
