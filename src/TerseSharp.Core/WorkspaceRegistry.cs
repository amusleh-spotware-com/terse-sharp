namespace TerseSharp.Core;

public sealed partial class WorkspaceRegistry(int maxWorkspaces = 4, bool watch = true) : IDisposable
{
    private readonly Dictionary<string, LoadedWorkspace> workspaces = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly Dictionary<string, DateTimeOffset> carriedEpochs = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly Dictionary<string, IReadOnlyList<LoadedWorkspace.HistoryEntry>> carriedHistory = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly Dictionary<string, LoadAxes> carriedAxes = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Lock map = new();
    private readonly int maxWorkspaces = maxWorkspaces;
    private readonly bool watch = watch;

    public Task<WorkspaceLoadResult> LoadAsync(string path, CancellationToken cancellationToken) =>
        LoadedAsync(path, null, cancellationToken);

    public Task<WorkspaceLoadResult> LoadAsync(string path, string? targetFramework, CancellationToken cancellationToken) =>
        LoadAsync(path, new LoadAxes(targetFramework), cancellationToken);

    public Task<WorkspaceLoadResult> LoadAsync(string path, LoadAxes axes, CancellationToken cancellationToken) =>
        LoadedAsync(path, axes, cancellationToken);

    private async Task<WorkspaceLoadResult> LoadedAsync(string path, LoadAxes? axes, CancellationToken cancellationToken)
    {
        var full = Path.GetFullPath(path);

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var existing = Existing(full);

            if (existing is not null && existing.Load.Axes.Same(axes ?? existing.Load.Axes))
            {
                existing.Touch();

                return existing.Load;
            }

            var eviction = existing is null ? evictions.Recalled(full) : null;
            var added = await AddAsync(
                Key(existing, full),
                WorkspaceSeed.Fresh(watch, axes ?? CarriedAxes(full)),
                cancellationToken).ConfigureAwait(false);

            existing?.Dispose();

            return eviction is null ? Reported(added) : Reported(added) with { Eviction = eviction };
        }
        finally
        {
            gate.Release();
            ReclaimIfRequested();
        }
    }

    public IReadOnlyList<LoadedWorkspace> All() => Snapshot();

    public bool Unload(string path, bool reclaim = true)
    {
        var full = Path.GetFullPath(path);
        LoadedWorkspace? workspace;

        lock (map)
        {
            if (!workspaces.Remove(full, out workspace))
                return false;

            if (reclaim)
            {
                carriedEpochs.Remove(full);
                carriedHistory.Remove(full);
                carriedAxes.Remove(full);
                Forget(full);
            }
            else
            {
                carriedEpochs[full] = workspace.ChangedSinceUtc;
                carriedHistory[full] = workspace.CarriedHistory();
                carriedAxes[full] = workspace.Load.Axes;
            }
        }

        FixerCatalog.Clear();
        workspace.Dispose();

        if (reclaim)
            Collect();

        return true;
    }

    public Result<WorkspaceLease> Resolve(string? workspaceHint, string? pathHint) =>
        Resolve(workspaceHint, pathHint, semantic: true);

    public Result<WorkspaceLease> Resolve(string? workspaceHint, string? pathHint, bool semantic, string? workingDirectory = null)
    {
        lock (map)
        {
            var loaded = workspaces.Values.ToArray();

            if (loaded.Length is 0)
                return Result.Fail<WorkspaceLease>(NothingLoaded());

            if (!string.IsNullOrWhiteSpace(workspaceHint))
                return Aliased(workspaceHint) is { } aliased ? Ok(aliased, semantic) : ByHint(loaded, workspaceHint, semantic);

            return ByPath(loaded, pathHint, semantic) ?? Housed(loaded, workingDirectory, semantic) ?? Single(loaded, semantic);
        }
    }

    public Result<WorkspaceLease> ResolveUnbound(string? workspaceHint, string? workingDirectory)
    {
        lock (map)
        {
            var loaded = workspaces.Values.ToArray();

            if (loaded.Length is 0)
                return Result.Fail<WorkspaceLease>(NothingLoaded());

            if (!string.IsNullOrWhiteSpace(workspaceHint))
                return Aliased(workspaceHint) is { } aliased ? Ok(aliased, semantic: false) : ByHint(loaded, workspaceHint, semantic: false);

            return Housed(loaded, workingDirectory, semantic: false) ?? Ok(MostRecent(loaded)!, semantic: false);
        }
    }

    private static Result<WorkspaceLease>? Housed(LoadedWorkspace[] loaded, string? workingDirectory, bool semantic)
    {
        if (loaded.Length < 2 || workingDirectory is not { Length: > 0 } directory)
            return null;

        var real = PathBoundary.RealDirectory(directory);
        var housing = loaded
            .Select(workspace => (Workspace: workspace, Root: PathBoundary.RealDirectory(workspace.Root)))
            .Where(entry => PathBoundary.Contains(entry.Root, real))
            .OrderByDescending(entry => entry.Root.Length)
            .Select(entry => entry.Workspace)
            .FirstOrDefault();

        return housing is null ? null : Ok(housing, semantic);
    }

    public void Dispose()
    {
        foreach (var workspace in Drain())
            workspace.Dispose();

        gate.Dispose();
    }

    private LoadedWorkspace[] Snapshot()
    {
        lock (map)
            return [.. workspaces.Values];
    }

    private LoadedWorkspace[] Drain()
    {
        lock (map)
        {
            var all = workspaces.Values.ToArray();

            workspaces.Clear();

            return all;
        }
    }

    private readonly record struct Addition(LoadedWorkspace Loaded, LoadedWorkspace[] Evicted);

    private async Task<Addition> AddAsync(string full, WorkspaceSeed seed, CancellationToken cancellationToken)
    {
        var loaded = await WorkspaceLoader.LoadAsync(full, seed with { ChangedSinceUtc = seed.ChangedSinceUtc ?? Carried(full), History = seed.History ?? CarriedHistory(full) }, cancellationToken).ConfigureAwait(false);
        var evicted = Store(full, loaded);

        if (evicted.Length > 0)
        {
            FixerCatalog.Clear();
            Interlocked.Exchange(ref reclaimRequested, 1);
        }

        foreach (var workspace in evicted)
            workspace.Dispose();

        return new(loaded, evicted);
    }

    private LoadAxes CarriedAxes(string full)
    {
        lock (map)
            return carriedAxes.GetValueOrDefault(full);
    }

    private DateTimeOffset? Carried(string full)
    {
        lock (map)
            return carriedEpochs.Remove(full, out var epoch) ? epoch : null;
    }

    private IReadOnlyList<LoadedWorkspace.HistoryEntry>? CarriedHistory(string full)
    {
        lock (map)
            return carriedHistory.Remove(full, out var history) ? history : null;
    }

    public void Settled(string path)
    {
        var full = Path.GetFullPath(path);

        lock (map)
            carriedHistory.Remove(full);
    }

    private TerseError NothingLoaded() =>
        carriedHistory.Keys.FirstOrDefault() is { } suspended ? Errors.Suspended(Path.GetFileName(suspended)) : Errors.NotLoaded();

    internal static void Reclaim()
    {
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }

    private LoadedWorkspace[] Store(string full, LoadedWorkspace loaded)
    {
        lock (map)
        {
            workspaces[full] = loaded;
            evictions.Forget(full);
            carriedAxes.Remove(full);

            var evicted = new List<LoadedWorkspace>();

            while (workspaces.Count > maxWorkspaces && Outgoing(full) is { } key && workspaces.Remove(key, out var oldest))
            {
                evicted.Add(oldest);
                evictions.Remember(key, full, maxWorkspaces, DateTimeOffset.UtcNow, WorkspaceIdentity.From(oldest) with { Evicted = true });
            }

            return [.. evicted];
        }
    }

    private Result<WorkspaceLease> ByHint(LoadedWorkspace[] loaded, string hint, bool semantic)
    {
        var best = Best(loaded, hint);

        return best switch
        {
            [_] when Rivals(hint) is { Length: > 0 } rivals => Result.Fail<WorkspaceLease>(Errors.AmbiguousWorkspace([.. Names(best), .. rivals])),
            [var only] => Ok(only, semantic),
            [] => Result.Fail<WorkspaceLease>(Missing(loaded, hint)),
            _ when OneCheckout([.. best.Select(workspace => workspace.Git)]) && AtWorktreeRoot(best, hint) is { } rooted => Rooted(rooted, best.Length, semantic),
            _ => Result.Fail<WorkspaceLease>(Errors.AmbiguousWorkspace(Names(best))),
        };
    }

    private static Result<WorkspaceLease>? ByPath(LoadedWorkspace[] loaded, string? pathHint, bool semantic)
    {
        if (string.IsNullOrWhiteSpace(pathHint))
            return null;

        var rooted = loaded.Where(workspace => PathBoundary.Contains(workspace.Root, pathHint)).ToArray();
        var matches = rooted.Length > 0 ? rooted : [.. loaded.Where(workspace => workspace.Contains(pathHint))];

        if (matches.Length > 0)
            return Ok(matches.MaxBy(workspace => workspace.Root.Length)!, semantic);

        return Path.IsPathRooted(pathHint) ? null : Holding(loaded, pathHint, semantic);
    }

    private static Result<WorkspaceLease> Single(LoadedWorkspace[] loaded, bool semantic) =>
        loaded.Length is 1
            ? Ok(loaded[0], semantic)
            : Result.Fail<WorkspaceLease>(Errors.AmbiguousWorkspace(Names(loaded)));

    private static int Tier(LoadedWorkspace workspace, string hint) =>
        Ranked(WorkspaceHint.Matched(workspace, hint), workspace.Git.WorktreeName, hint);

    internal static int Tier(string solutionPath, string root, string worktreeName, string hint) =>
        Ranked(WorkspaceHint.Matched(solutionPath, root, worktreeName, hint), worktreeName, hint);

    internal static int Ranked(int tier, string worktreeName, string hint) =>
        tier is int.MaxValue ? tier : (2 * tier) + (WorkspaceHint.Same(worktreeName, hint) ? 0 : 1);

    private static Result<WorkspaceLease> Ok(LoadedWorkspace workspace, bool semantic)
    {
        workspace.Touch(semantic);

        return Result.Ok(workspace.Lease());
    }

    private static LoadedWorkspace[] Best(LoadedWorkspace[] loaded, string hint)
    {
        var ranked = loaded.Select(workspace => (Workspace: workspace, Tier: Tier(workspace, hint)))
            .Where(entry => entry.Tier is not int.MaxValue)
            .ToArray();

        return ranked.Length is 0
            ? []
            : [.. ranked.Where(entry => entry.Tier == ranked.Min(other => other.Tier)).Select(entry => entry.Workspace)];
    }

    private static string[] Names(LoadedWorkspace[] loaded) =>
        [.. loaded.Select(workspace => Path.GetFileName(workspace.SolutionPath) + " (" + workspace.Git.WorktreeName + ") -> " + workspace.SolutionPath)];

    public Task<WorkspaceLoadResult> ReloadAsync(string path, CancellationToken cancellationToken) =>
        ReloadAsync(path, default, cancellationToken);

    public async Task<WorkspaceLoadResult> ReloadAsync(string path, LoadAxes axes, CancellationToken cancellationToken) =>
        Reported(await SwapAsync(Path.GetFullPath(path), null, axes, cancellationToken).ConfigureAwait(false));

    private WorkspaceLoadResult Reported(Addition added) => added.Evicted is []
        ? added.Loaded.Load
        : added.Loaded.Load with { Displaced = WorkspaceEviction.Displaced(added.Evicted, maxWorkspaces) };

    private WorkspaceSeed Seed(LoadedWorkspace? previous) => previous is null
        ? WorkspaceSeed.Fresh(watch)
        : new WorkspaceSeed(
            previous.Sync.Generations.Reloaded(),
            watch,
            previous.UndoNote(),
            previous.Load.Axes,
            previous.ChangedSinceUtc);
    public async Task<WorkspaceLoadResult> RefreshAsync(LoadedWorkspace stale, CancellationToken cancellationToken) =>
        Reported(await SwapAsync(Path.GetFullPath(stale.SolutionPath), stale, default, cancellationToken).ConfigureAwait(false));

    private async Task<Addition> SwapAsync(string full, LoadedWorkspace? stale, LoadAxes axes, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var previous = Existing(full);

            if (stale is not null && !ReferenceEquals(previous, stale))
                return new(previous ?? stale, []);

            var seed = Seed(previous);
            var added = await AddAsync(Key(previous, full), seed with { Axes = axes.Over(seed.Axes) }, cancellationToken).ConfigureAwait(false);

            previous?.Dispose();

            return added;
        }
        finally
        {
            gate.Release();
            ReclaimIfRequested();
        }
    }

    private LoadedWorkspace? Existing(string full)
    {
        lock (map)
        {
            if (workspaces.TryGetValue(full, out var direct))
                return direct;

            var real = PathBoundary.RealPath(full);

            return workspaces.Values.FirstOrDefault(workspace =>
                PathBoundary.SameFile(workspace.SolutionPath, full)
                || PathBoundary.RealPath(workspace.SolutionPath).Equals(real, PathBoundary.Comparison));
        }
    }

    private static string Key(LoadedWorkspace? previous, string full) =>
        previous is null ? full : Path.GetFullPath(previous.SolutionPath);

    private int reclaimRequested;

    private void ReclaimIfRequested()
    {
        if (Interlocked.Exchange(ref reclaimRequested, 0) is not 0)
            Collect();
    }

    public int DropIdleCompilations(TimeSpan idleFor) =>
        DropIdleCompilations(idleFor, GC.GetTotalMemory(forceFullCollection: false));

    internal int DropIdleCompilations(TimeSpan idleFor, long managedBytes) =>
        DropIdleCompilations(idleFor, managedBytes, UnderPressure(managedBytes));

    internal int DropIdleCompilations(TimeSpan idleFor, long managedBytes, bool pressured)
    {
        if (idleFor <= TimeSpan.Zero)
            return 0;

        if (!pressured && Serving(idleFor))
        {
            ReclaimGarbage(managedBytes);

            return 0;
        }

        var dropped = Dropped(Snapshot(), idleFor, pressured);

        if (dropped > 0)
            Collect();
        else
            ReclaimGarbage(managedBytes);

        return dropped;
    }

    public ServedCall Serve()
    {
        Interlocked.Increment(ref inFlight);

        return new ServedCall(this);
    }

    private void Served()
    {
        Interlocked.Exchange(ref lastServedTicks, DateTimeOffset.UtcNow.UtcTicks);
        Interlocked.Decrement(ref inFlight);
    }

    private bool Serving(TimeSpan idleFor) =>
        Volatile.Read(ref inFlight) > 0
        || DateTimeOffset.UtcNow.UtcTicks - Volatile.Read(ref lastServedTicks) < idleFor.Ticks;

    private int inFlight;
    private long lastServedTicks;

    public readonly struct ServedCall(WorkspaceRegistry registry) : IDisposable
    {
        public void Dispose() => registry.Served();
    }

    private static bool Releasable(LoadedWorkspace workspace, TimeSpan idleFor, bool pressured) =>
            !workspace.CompilationsDropped
            && workspace.Idle >= (pressured ? MinimumIdle : idleFor);

    private const long PressureFloor = 2L * 1024 * 1024 * 1024;

    internal static long Pressure(long availableBytes) => Math.Max(PressureFloor, availableBytes / 5 * 3);

    private static readonly TimeSpan MinimumIdle = TimeSpan.FromMinutes(1);
    private static readonly string[] SolutionExtensions = [".sln", ".slnx", ".slnf"];
    private static readonly string[] ProjectFileExtensions = [".csproj", ".vbproj", ".fsproj"];

    public TimeSpan IdleFor { get; init; }

    private static Result<WorkspaceLease>? Holding(LoadedWorkspace[] loaded, string pathHint, bool semantic)
    {
        var holders = loaded.Where(workspace => Present(workspace.Root, pathHint)).ToArray();

        return holders.Length is 1 ? Ok(holders[0], semantic) : null;
    }

    private static bool Present(string root, string relative)
    {
        var full = Path.Combine(root, relative);

        return PathBoundary.Contains(root, full) && (File.Exists(full) || Directory.Exists(full));
    }

    private static LoadedWorkspace? MostRecent(LoadedWorkspace[] loaded)
    {
        LoadedWorkspace? recent = null;

        foreach (var workspace in loaded)
        {
            if (recent is null || workspace.LastUsedUtc > recent.LastUsedUtc)
                recent = workspace;
        }

        return recent;
    }

    private static int Dropped(LoadedWorkspace[] loaded, TimeSpan idleFor, bool pressured)
    {
        var recent = MostRecent(loaded);
        var dropped = 0;

        foreach (var workspace in loaded)
        {
            var squeezed = pressured && !ReferenceEquals(workspace, recent);

            if (Releasable(workspace, idleFor, squeezed) && workspace.DropCompilations(Cause(workspace, idleFor, squeezed)))
                dropped++;
        }

        return dropped;
    }

    public Func<bool> Pressured { get; init; } = static () => UnderPressure(GC.GetTotalMemory(forceFullCollection: false));

    private static string[] Suggested(LoadedWorkspace[] loaded, string hint) =>
    [
        .. Unloaded([.. loaded.Select(workspace => workspace.Root)], hint)
            .Concat(loaded.SelectMany(workspace => InCheckout(workspace, hint)))
            .Distinct(PathBoundary.Comparer),
    ];

    private static string[] InCheckout(LoadedWorkspace workspace, string hint) => workspace.Git.Root is { } checkout
        ? [.. Unloaded([checkout], hint), .. Unloaded([checkout], Path.Join(hint, Path.GetRelativePath(checkout, workspace.SolutionPath)))]
        : [];

    internal static string[] Unloaded(IReadOnlyList<string> roots, string hint)
    {
        if (hint.AsSpan().IndexOfAny('*', '?', '\0') >= 0)
            return [];

        try
        {
            return [.. Candidates(roots, hint).SelectMany(Loadable).Distinct(StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return [];
        }
    }

    private static IEnumerable<string> Candidates(IReadOnlyList<string> roots, string hint) => Path.IsPathRooted(hint)
        ? [Path.GetFullPath(hint)]
        : roots.Select(root => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root))))
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(parent => Path.GetFullPath(Path.Combine(parent, hint)));

    private static string[] Loadable(string path) => path switch
    {
        _ when File.Exists(path) => IsLoadable(path) ? [path] : [],
        _ when !Directory.Exists(path) => [],
        _ => Entries(path, SolutionExtensions) is { Length: > 0 } solutions ? solutions : Entries(path, ProjectFileExtensions),
    };

    private static bool IsLoadable(string path) =>
        Path.GetExtension(path) is var extension && SolutionExtensions.Concat(ProjectFileExtensions).Contains(extension, StringComparer.OrdinalIgnoreCase);

    private static string[] Entries(string directory, string[] extensions) =>
        [.. Directory.EnumerateFiles(directory)
        .Where(path => extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
        .Order(StringComparer.Ordinal)];

    public LoadedWorkspace[] Named(string hint)
    {
        lock (map)
        {
            if (Aliased(hint) is { } aliased)
                return [aliased];
        }

        return Best([.. Snapshot().Where(workspace => WorkspaceHint.Matched(workspace, hint) < WorkspaceHint.Suffix)], hint);
    }

    public Result<WorkspaceLease> ResolveSelecting(string? workspaceHint, bool semantic, Func<LoadedWorkspace, bool> answers)
    {
        if (!string.IsNullOrWhiteSpace(workspaceHint))
            return Resolve(workspaceHint, null, semantic);

        var probed = LeaseAll();

        try
        {
            return probed.Length > 1 && Answering(probed, answers) is { } only
                ? Resolve(only.SolutionPath, null, semantic)
                : Resolve(null, null, semantic);
        }
        finally
        {
            foreach (var lease in probed)
                lease.Dispose();
        }
    }

    public WorkspaceLease[] LeaseAll()
    {
        lock (map)
            return [.. workspaces.Values.Select(workspace => workspace.Lease())];
    }

    private static LoadedWorkspace? Answering(WorkspaceLease[] probed, Func<LoadedWorkspace, bool> answers)
    {
        LoadedWorkspace? only = null;

        foreach (var lease in probed)
        {
            if (!answers(lease.Workspace))
                continue;

            if (only is not null)
                return null;

            only = lease.Workspace;
        }

        return only;
    }

    private readonly EvictionMemory evictions = new();

    private static LoadedWorkspace? AtWorktreeRoot(LoadedWorkspace[] tied, string hint)
    {
        LoadedWorkspace? rooted = null;

        foreach (var workspace in tied)
        {
            if (WorkspaceHint.Matched(workspace, hint) is not WorkspaceHint.Worktree)
                return null;

            if (!SitsAtWorktreeRoot(workspace.Root, workspace.Git))
                continue;

            if (rooted is not null)
                return null;

            rooted = workspace;
        }

        return rooted;
    }

    internal static bool SitsAtWorktreeRoot(string root, GitContext git) => PathBoundary.SameFile(root, git.Root);

    private static Result<WorkspaceLease> Rooted(LoadedWorkspace workspace, int tied, bool semantic)
    {
        workspace.Touch(semantic);

        return Result.Ok(workspace.Lease() with { Note = new WorkspaceNote(workspace.Git.WorktreeName, workspace.SolutionPath, WorktreeNote(workspace, tied)) });
    }

    internal static string WorktreeNote(LoadedWorkspace workspace, int tied) => string.Create(
        CultureInfo.InvariantCulture,
        $"workspace={Path.GetFileName(workspace.SolutionPath)} ({workspace.Git.WorktreeName}) - the worktree name matches {tied} loaded solutions and this one sits at its root; pass the solution file name for another");

    internal static bool OneCheckout(GitContext[] gits) =>
        gits is [{ Root: { } first }, ..] && Array.TrueForAll(gits, git => PathBoundary.SameFile(git.Root, first));

    private const long ReclaimFloor = 2L * 1024 * 1024 * 1024;
    private long reclaimedBytes;
    private int reclaims;
    private int deferredReclaims;

    public int Reclaims => Volatile.Read(ref reclaims);

    public int DeferredReclaims => Volatile.Read(ref deferredReclaims);

    private void ReclaimGarbage(long managedBytes)
    {
        if (managedBytes - Volatile.Read(ref reclaimedBytes) < ReclaimFloor)
            return;

        if (Volatile.Read(ref inFlight) is 0)
            Collect();
        else
            Interlocked.Increment(ref deferredReclaims);
    }

    private void Collect()
    {
        Reclaim();
        Interlocked.Exchange(ref reclaimedBytes, GC.GetTotalMemory(forceFullCollection: false));
        Interlocked.Increment(ref reclaims);
    }

    internal static bool UnderPressure(long managedBytes)
    {
        var info = GC.GetGCMemoryInfo();

        return UnderPressure(info.TotalAvailableMemoryBytes, info.MemoryLoadBytes, info.HighMemoryLoadThresholdBytes, managedBytes);
    }

    internal static bool UnderPressure(long totalBytes, long loadBytes, long highLoadBytes, long managedBytes) =>
        managedBytes >= PressureFloor
        && (HighLoad(loadBytes, highLoadBytes) || managedBytes >= Pressure(Headroom(totalBytes, loadBytes, managedBytes)));

    internal static bool HighLoad(long loadBytes, long highLoadBytes) =>
        highLoadBytes > 0 && loadBytes >= highLoadBytes;

    internal static long Headroom(long totalBytes, long loadBytes, long managedBytes)
    {
        if (loadBytes <= 0 || loadBytes >= totalBytes)
            return totalBytes;

        var free = totalBytes - loadBytes;

        return managedBytes > long.MaxValue - free ? long.MaxValue : free + managedBytes;
    }

    internal static CompilationDiscard Cause(LoadedWorkspace workspace, TimeSpan idleFor, bool squeezed) =>
        squeezed && workspace.Idle < idleFor ? CompilationDiscard.Pressure : CompilationDiscard.Idle;

    private readonly Dictionary<string, string> aliases = [with(StringComparer.OrdinalIgnoreCase)];

    public string? AliasHolder(string name, string solutionPath)
    {
        lock (map)
            return Held(name, Path.GetFullPath(solutionPath));
    }

    public bool Alias(string name, string solutionPath)
    {
        var full = Path.GetFullPath(solutionPath);

        lock (map)
        {
            if (!workspaces.ContainsKey(full) || Held(name, full) is not null)
                return false;

            Forget(full);
            aliases[name] = full;

            return true;
        }
    }

    private string? Held(string name, string full) =>
        aliases.TryGetValue(name, out var held) && workspaces.ContainsKey(held) && !WorkspaceHint.Same(held, full) ? held : null;

    private LoadedWorkspace? Aliased(string hint) =>
        aliases.TryGetValue(hint, out var full) && workspaces.TryGetValue(full, out var workspace) ? workspace : null;

    private void Forget(string full)
    {
        foreach (var (name, held) in aliases)
        {
            if (WorkspaceHint.Same(held, full))
                aliases.Remove(name);
        }
    }
}
