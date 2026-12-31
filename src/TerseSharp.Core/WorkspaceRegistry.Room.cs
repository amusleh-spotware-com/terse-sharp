namespace TerseSharp.Core;

public sealed partial class WorkspaceRegistry
{
    private string[] yielded = [];

    public int Spare { get; init; }

    public Func<bool> HasRoom { get; init; } = static () => GC.GetGCMemoryInfo() is var memory && IsRoomy(memory.TotalAvailableMemoryBytes, memory.MemoryLoadBytes);

    public TimeProvider Clock { get; init; } = TimeProvider.System;

    public Action<WorkspaceRegistry> LoadedSetChanged { get; init; } = static _ => { };

    internal static bool IsRoomy(long totalBytes, long loadBytes) => loadBytes <= totalBytes / 4 * 3;

    public async Task<bool> YieldSpareAsync(string incoming, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var retired = Retired(Surplus(Path.GetFullPath(incoming)));

            yielded = [.. yielded, .. retired];

            if (retired.Length > 0)
                LoadedSetChanged(this);

            return retired.Length > 0;
        }
        finally
        {
            gate.Release();
            ReclaimIfRequested();
        }
    }

    private IEnumerable<string> Yielded(string arriving) =>
        Interlocked.Exchange(ref yielded, []).Where(path => !PathBoundary.SameFile(path, arriving));

    private LoadedWorkspace[] Surplus(string incoming)
    {
        lock (map)
            return Trimmed(incoming, maxWorkspaces);
    }

    private int Limit() => Spare > 0 && HasRoom() ? maxWorkspaces + Spare : maxWorkspaces;

    private int LimitThatEvicted(string evicted) => evictions.Recalled(Path.GetFullPath(evicted))?.Capacity ?? maxWorkspaces;

    private LoadedWorkspace[] Trimmed(string kept, int limit)
    {
        List<LoadedWorkspace> evicted = [];

        while (workspaces.Count > limit && Outgoing(kept) is { } key && workspaces.Remove(key, out var oldest))
        {
            evicted.Add(oldest);
            evictions.Remember(key, kept, limit, Clock.GetUtcNow(), WorkspaceIdentity.From(oldest) with { Evicted = true });
        }

        return [.. evicted];
    }

    private string[] Retired(LoadedWorkspace[] evicted)
    {
        if (evicted.Length > 0)
        {
            FixerCatalog.Clear();
            Interlocked.Exchange(ref reclaimRequested, 1);
        }

        foreach (var workspace in evicted)
            workspace.Dispose();

        return Array.ConvertAll(evicted, static workspace => workspace.SolutionPath);
    }
}
