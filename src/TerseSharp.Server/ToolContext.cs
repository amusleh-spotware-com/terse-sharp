using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.Server;

public readonly record struct ToolLatency(int Calls, double ResolveMs, double SyncMs, double ActionMs);

internal readonly record struct QueuedPhases(long LoadMs, long ResolveMs, long SyncMs, long ReloadMs, long RanMs)
{
    public long QueuedMs => LoadMs + ResolveMs + SyncMs + ReloadMs;
}

internal readonly record struct QueueMarks(long Started, long Loaded, long Resolved, long Synced, long Reloaded)
{
    public static QueueMarks Unsynced(long started, long loaded)
    {
        var resolved = Stopwatch.GetTimestamp();

        return new(started, loaded, resolved, resolved, resolved);
    }

    public QueuedPhases Phases(long finished) =>
        new(Milliseconds(Started, Loaded), Milliseconds(Loaded, Resolved), Milliseconds(Resolved, Synced), Milliseconds(Synced, Reloaded), Milliseconds(Reloaded, finished));

    private static long Milliseconds(long from, long to) => (to - from) * 1000 / Stopwatch.Frequency;
}

public sealed class ToolContext(WorkspaceRegistry registry, bool readOnly, ToolSurface surface = default) : IDisposable
{
    private Task<WorkspaceMarkup> scanned = Task.FromResult(WorkspaceMarkup.Every);

    private Task ready = Task.CompletedTask;

    public WorkspaceRegistry Registry { get; } = registry;

    public bool ReadOnly { get; } = readOnly;

    public ToolSurface Surface { get; } = surface;

    public Func<CancellationToken, Task>? ToolsChanged { get; set; }

    public string? PreloadFailure { get; private set; }

    internal Task Announcement { get; private set; } = Task.CompletedTask;

    public void BeginPreload(string target, CancellationToken cancellationToken)
    {
        var root = Path.GetDirectoryName(Path.GetFullPath(target)) ?? target;
        var scan = Surface.MarkupDerived
            ? Task.Run(() => WorkspaceMarkup.Scan(root), CancellationToken.None)
            : Task.FromResult(WorkspaceMarkup.Every);

        preloading = Pending(target);
        Preload(Task.Run(() => Registry.LoadAsync(target, cancellationToken), cancellationToken), scan, cancellationToken);
    }

    public Task ReadyAsync() => ready;

    internal void Preload(Task load) => ready = ObserveAsync(load);

    internal void Preload(Task load, Task<WorkspaceMarkup> scan, CancellationToken cancellationToken)
    {
        scanned = scan;
        Preload(load);
        Announcement = AnnouncedAsync(scan, cancellationToken);
    }

    public async Task<string> WithSymbolAsync(
        string? workspace,
        string? symbolId,
        Func<LoadedWorkspace, ISymbol, Task<string>> action,
        CancellationToken cancellationToken,
        string? path = null,
        Func<LoadedWorkspace, string?>? guard = null,
        bool typesOnly = false,
        bool referenced = false,
        Func<LoadedWorkspace, TerseError, Task<string>>? unresolved = null)
    {
        if (symbolId is not { Length: > 0 } requested)
            return Errors.Blank("symbolId", "symbol").Render();

        var started = Stopwatch.GetTimestamp();

        await ready.ConfigureAwait(false);

        return await ToolBoundary.RunAsync(async () =>
        {
            var (resolved, marks) = await ResolveAsync(workspace, path, semantic: true, started, cancellationToken).ConfigureAwait(false);

            if (!resolved.IsOk)
                return resolved.Error!.Render();

            using var lease = resolved.Value!;
            var holder = Holder(lease.Workspace);

            lease.Workspace.MarkRead();

            if (guard?.Invoke(lease.Workspace) is { } refused)
                return refused;

            var answer = await AttributedAsync(lease.Workspace, async () =>
            {
                var resolution = await SymbolLookup.ResolveNotedAsync(lease.Workspace, requested, path, cancellationToken, typesOnly, referenced).ConfigureAwait(false);

                if (resolution.Symbol is { IsOk: true, Value: { } symbol })
                    return NotedFromName(await action(lease.Workspace, symbol).ConfigureAwait(false), resolution.FromName, symbol);

                return unresolved is null ? resolution.Symbol.Error!.Render() : await unresolved(lease.Workspace, resolution.Symbol.Error!).ConfigureAwait(false);
            }).ConfigureAwait(false);

            return Queued(Noted(answer, lease.Note), marks.Phases(Stopwatch.GetTimestamp()), holder);
        }).ConfigureAwait(false);
    }
    public Task<string> WithWorkspace(
        string? workspace,
        string? pathHint,
        Func<LoadedWorkspace, string> action,
        bool semantic = true,
        CancellationToken cancellationToken = default) =>
        WithWorkspaceAsync(workspace, pathHint, loaded => Task.FromResult(action(loaded)), semantic, cancellationToken);

    public async Task<string> WithWorkspaceAsync(
    string? workspace,
    string? pathHint,
    Func<LoadedWorkspace, Task<string>> action,
    bool semantic = true,
    CancellationToken cancellationToken = default)
    {
        var started = Stopwatch.GetTimestamp();

        await ready.ConfigureAwait(false);

        return await ToolBoundary.RunAsync(async () =>
        {
            var (resolved, marks) = await ResolveAsync(workspace, pathHint, semantic, started, cancellationToken).ConfigureAwait(false);

            if (!resolved.IsOk)
                return resolved.Error!.Render();

            using var lease = resolved.Value!;
            var holder = Holder(lease.Workspace);

            lease.Workspace.MarkRead();
            var answer = semantic
                ? await AttributedAsync(lease.Workspace, () => action(lease.Workspace)).ConfigureAwait(false)
                : await action(lease.Workspace).ConfigureAwait(false);

            return Queued(Noted(answer, lease.Note), marks.Phases(Stopwatch.GetTimestamp()), holder);
        }).ConfigureAwait(false);
    }

    public async Task<string> WithUnboundWorkspaceAsync(string? workspace, Func<LoadedWorkspace, Task<string>> action)
    {
        var started = Stopwatch.GetTimestamp();

        await ready.ConfigureAwait(false);

        return await ToolBoundary.RunAsync(async () =>
        {
            var loaded = Stopwatch.GetTimestamp();
            var resolved = Registry.ResolveUnbound(workspace, Environment.CurrentDirectory);
            var marks = QueueMarks.Unsynced(started, loaded);

            if (!resolved.IsOk)
                return resolved.Error!.Render();

            using var lease = resolved.Value!;
            var holder = Holder(lease.Workspace);

            lease.Workspace.MarkRead();

            return Queued(Noted(await action(lease.Workspace).ConfigureAwait(false), lease.Note), marks.Phases(Stopwatch.GetTimestamp()), holder);
        }).ConfigureAwait(false);
    }

    public async Task<string> WithWorkingWorkspaceAsync(string? workspace, string? pathHint, Func<LoadedWorkspace, Task<string>> action)
    {
        var started = Stopwatch.GetTimestamp();

        await ready.ConfigureAwait(false);

        return await ToolBoundary.RunAsync(async () =>
        {
            var loaded = Stopwatch.GetTimestamp();
            var resolved = Registry.Resolve(workspace, pathHint, semantic: false, Environment.CurrentDirectory);
            var marks = QueueMarks.Unsynced(started, loaded);

            if (!resolved.IsOk)
                return resolved.Error!.Render();

            using var lease = resolved.Value!;
            var holder = Holder(lease.Workspace);

            lease.Workspace.MarkRead();
            var answer = await action(lease.Workspace).ConfigureAwait(false);
            var housed = HousedBy(workspace, pathHint, lease.Workspace) is { } note ? TrailingToken.Appended(answer, note) : answer;

            return Queued(Noted(housed, lease.Note), marks.Phases(Stopwatch.GetTimestamp()), holder);
        }).ConfigureAwait(false);
    }

    private static ActiveRun? Holder(LoadedWorkspace answering)
    {
        RootMeter.Answered(answering.Root);

        return ActiveRuns.Holding(answering.SolutionPath);
    }

    private string? HousedBy(string? workspace, string? pathHint, LoadedWorkspace chosen) =>
        Chose(workspace, pathHint, chosen)
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"workspace={Path.GetFileName(chosen.SolutionPath)} ({chosen.Git.WorktreeName}) - {Registry.All().Count} are loaded and this one holds the server's working directory; pass workspace= for another")
            : null;

    private bool Chose(string? workspace, string? pathHint, LoadedWorkspace chosen) =>
        string.IsNullOrWhiteSpace(workspace) && Registry.All().Count > 1 && !Hinted(pathHint, chosen);

    private static bool Hinted(string? pathHint, LoadedWorkspace chosen) =>
        pathHint is { Length: > 0 } && chosen.Contains(PathGuard.Full(chosen.Root, pathHint));

    public string? RejectWrite() => ReadOnly
        ? new TerseError(TerseErrorCode.ReadOnly, "the server is running with --read-only", "restart without --read-only").Render()
        : null;

    public Task<string> WithTargetAsync(
        string? workspace,
        string? pathHint,
        Func<WorkspaceTarget, Task<string>> action,
        CancellationToken cancellationToken = default) =>
        WithTargetAsync(workspace, pathHint, (target, _) => action(target), cancellationToken: cancellationToken);
    public async Task<string> WithTargetAsync(
        string? workspace,
        string? pathHint,
        Func<WorkspaceTarget, CancellationToken, Task<string>> action,
        bool changed = false,
        bool tests = false,
        string spawns = "",
        bool binaries = false,
        TimeSpan wait = default,
        CancellationToken cancellationToken = default)
    {
        await ready.ConfigureAwait(false);

        return await ToolBoundary.RunAsync(async () =>
        {
            var target = await TargetAsync(workspace, pathHint, changed, tests, cancellationToken).ConfigureAwait(false);

            var run = binaries
                ? async (entered, token) => await action(entered with { Stale = await StaleAsync(workspace, pathHint, entered, token).ConfigureAwait(false) }, token).ConfigureAwait(false)
                : action;

            Func<CancellationToken, Task<Result<WorkspaceTarget>>>? requeued = changed ? token => TargetAsync(workspace, pathHint, changed: true, tests, token) : null;

            return target.IsOk
                ? Noted(await SpawnedAsync(target.Value!, spawns, pathHint, run, wait, requeued, cancellationToken).ConfigureAwait(false), target.Value.Note)
                : target.Error!.Render();
        }).ConfigureAwait(false);
    }

    private async Task<Result<WorkspaceTarget>> TargetAsync(
        string? workspace,
        string? pathHint,
        bool changed,
        bool tests,
        CancellationToken cancellationToken)
    {
        if (!changed)
            return Target(workspace, pathHint, changed: false, tests);

        var resolved = Registry.Resolve(workspace, pathHint);

        if (!resolved.IsOk)
            return Result.Fail<WorkspaceTarget>(resolved.Error!);

        var synced = await SyncedAsync(resolved.Value!, workspace, pathHint, cancellationToken).ConfigureAwait(false);

        if (!synced.IsOk)
            return Result.Fail<WorkspaceTarget>(synced.Error!);

        using var lease = synced.Value!;

        RootMeter.Answered(lease.Workspace.Root);

        return Result.Ok(Described(lease.Workspace, changed: true, tests) with { Note = lease.Note });
    }

    private Result<WorkspaceTarget> Target(string? workspace, string? pathHint, bool changed, bool tests = false)
    {
        var resolved = Registry.Resolve(workspace, pathHint);

        if (!resolved.IsOk)
            return Result.Fail<WorkspaceTarget>(resolved.Error!);

        using var lease = resolved.Value!;

        RootMeter.Answered(lease.Workspace.Root);

        return Result.Ok(Described(lease.Workspace, changed, tests) with { Note = lease.Note });
    }

    private async Task<ImmutableArray<StaleBinary>> StaleAsync(string? workspace, string? pathHint, WorkspaceTarget target, CancellationToken cancellationToken)
    {
        var resolved = Registry.Resolve(workspace, pathHint);

        if (!resolved.IsOk)
            return [];

        using var lease = resolved.Value!;

        return await Task.Run(() => StaleBinaries.Detect(lease.Workspace.Solution, StaleRoots(lease.Workspace, pathHint, target)), cancellationToken).ConfigureAwait(false);
    }

    private static WorkspaceTarget Described(LoadedWorkspace loaded, bool changed, bool tests = false) => new(
            loaded.SolutionPath,
            loaded.Root,
            ProjectPaths(loaded),
            changed ? ChangedTestSelection.Select(loaded) : default,
            tests ? TestProjectsOf(loaded) : default,
            SelfBuild.RunningAssemblyOf(loaded));

    public void Dispose() => Registry.Dispose();

    public void Prepare()
    {
        foreach (var loaded in Registry.All())
            loaded.Prepare();
    }

    private async Task ObserveAsync(Task load)
    {
        try
        {
            await load.ConfigureAwait(false);
            Prepare();
        }
        catch (OperationCanceledException)
        {
            PreloadFailure = "the workspace preload was cancelled";
        }
        catch (Exception exception)
        {
            PreloadFailure = string.Create(CultureInfo.InvariantCulture, $"{exception.GetType().Name}: {exception.Message}");
        }
    }

    private async Task<(Result<WorkspaceLease> Resolved, QueueMarks Marks)> ResolveAsync(
        string? workspace,
        string? pathHint,
        bool semantic,
        long started,
        CancellationToken cancellationToken)
    {
        var loaded = Stopwatch.GetTimestamp();
        var resolved = Registry.Resolve(workspace, pathHint, semantic);
        var marks = QueueMarks.Unsynced(started, loaded);

        if (!semantic || !resolved.IsOk)
            return (resolved, marks);

        var (synced, syncedAt) = await SyncTimedAsync(resolved.Value!, workspace, pathHint, cancellationToken).ConfigureAwait(false);

        return (synced, marks with { Synced = syncedAt, Reloaded = Stopwatch.GetTimestamp() });
    }

    private async Task<Result<WorkspaceLease>> SyncedAsync(
        WorkspaceLease lease,
        string? workspace,
        string? pathHint,
        CancellationToken cancellationToken) =>
        (await SyncTimedAsync(lease, workspace, pathHint, cancellationToken).ConfigureAwait(false)).Lease;

    private async Task<(Result<WorkspaceLease> Lease, long Synced)> SyncTimedAsync(
        WorkspaceLease lease,
        string? workspace,
        string? pathHint,
        CancellationToken cancellationToken)
    {
        bool reload;

        try
        {
            reload = await lease.Workspace.Sync.SyncAsync(lease.Workspace, pathHint, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            lease.Dispose();

            throw;
        }

        var synced = Stopwatch.GetTimestamp();

        return (reload ? await ReloadedAsync(lease, workspace, pathHint, cancellationToken).ConfigureAwait(false) : Result.Ok(lease), synced);
    }

    private async Task<Result<WorkspaceLease>> ReloadedAsync(
        WorkspaceLease lease,
        string? workspace,
        string? pathHint,
        CancellationToken cancellationToken)
    {
        var stale = lease.Workspace;

        lease.Dispose();

        await Registry.RefreshAsync(stale, cancellationToken).ConfigureAwait(false);

        return Registry.Resolve(workspace, pathHint);
    }

    public bool OutsideEveryWorkspace(string path) =>
            Path.IsPathRooted(path)
            && Registry.All().All(loaded => !loaded.Contains(Path.GetFullPath(path)));

    public bool Unhoused(string path) =>
        OutsideEveryWorkspace(path)
        && !(LoadingRoot(null) is { } root && PathBoundary.Contains(root, Path.GetFullPath(path)));

    public bool ReadsAlone([NotNullWhen(true)] string? path) =>
        path is { Length: > 0 } && SourceFile.IsCSharp(path) && Unhoused(path) && File.Exists(path);

    private static ImmutableArray<string> ProjectPaths(LoadedWorkspace workspace)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var project in workspace.Solution.Projects)
        {
            if (project.FilePath is { Length: > 0 } path)
                paths.Add(path);
        }

        return [.. paths.Order(StringComparer.Ordinal)];
    }

    private async Task<string> AttributedAsync(LoadedWorkspace loaded, Func<Task<string>> action)
    {
        try
        {
            return await NotedAsync(loaded, action).ConfigureAwait(false);
        }
        finally
        {
            loaded.Warm(Registry.Pressured);
        }
    }

    public async Task<ToolLatency> MeasureAsync(int calls, CancellationToken cancellationToken)
    {
        (long Resolve, long Sync, long Action) total = default;

        for (var call = 0; call < calls; call++)
        {
            var sample = await SampleAsync(cancellationToken).ConfigureAwait(false);

            total = (total.Resolve + sample.Resolve, total.Sync + sample.Sync, total.Action + sample.Action);
        }

        return new ToolLatency(calls, Average(total.Resolve, calls), Average(total.Sync, calls), Average(total.Action, calls));
    }

    private async Task<(long Resolve, long Sync, long Action)> SampleAsync(CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var found = Registry.Resolve(null, null, semantic: true);
        var resolve = stopwatch.ElapsedTicks;

        if (!found.IsOk)
            return (resolve, 0, 0);

        stopwatch.Restart();
        var synced = await SyncedAsync(found.Value!, null, null, cancellationToken).ConfigureAwait(false);
        var sync = stopwatch.ElapsedTicks;

        if (!synced.IsOk)
            return (resolve, sync, 0);

        using var lease = synced.Value!;

        stopwatch.Restart();
        _ = lease.Workspace.Solution.ProjectIds.Count;

        return (resolve, sync, stopwatch.ElapsedTicks);
    }

    private static double Average(long ticks, int calls) =>
        calls is 0 ? 0 : ticks * 1000d / (Stopwatch.Frequency * calls);

    public async Task<PhaseLatency> MeasurePhasesAsync(CancellationToken cancellationToken)
    {
        var found = Registry.Resolve(null, null, semantic: true);

        if (!found.IsOk)
            return new PhaseLatency(string.Empty, 0, 0, 0, 0);

        var synced = await SyncedAsync(found.Value!, null, null, cancellationToken).ConfigureAwait(false);

        if (!synced.IsOk)
            return new PhaseLatency(string.Empty, 0, 0, 0, 0);

        using var lease = synced.Value!;

        return await PhaseProbe.MeasureAsync(lease.Workspace, cancellationToken).ConfigureAwait(false);
    }

    public WorkspaceMarkup Served() => ToolProfile.Served(Registry);

    public async Task AnnounceAsync(WorkspaceMarkup before, CancellationToken cancellationToken)
    {
        if (!Surface.MarkupDerived || ToolsChanged is not { } notify)
            return;

        var served = await ToolProfile.ServedAsync(Registry, cancellationToken).ConfigureAwait(false);
        var baseline = Baseline(before);

        if (served.Union(baseline) == baseline)
            return;

        await notify(cancellationToken).ConfigureAwait(false);
    }

    public async Task<WorkspaceMarkup> ServedAsync(CancellationToken cancellationToken) =>
        ready.IsCompleted
            ? await ToolProfile.ServedAsync(Registry, cancellationToken).ConfigureAwait(false)
            : await scanned.WaitAsync(cancellationToken).ConfigureAwait(false);

    public async Task<WorkspaceMarkup> ListedAsync(CancellationToken cancellationToken)
    {
        var served = await ServedAsync(cancellationToken).ConfigureAwait(false);

        lock (listing)
        {
            var advertised = listed?.Union(served) ?? served;

            listed = advertised;

            return advertised;
        }
    }

    public async Task<WorkspaceMarkup> AdvertisedAsync(CancellationToken cancellationToken)
    {
        var served = await ToolProfile.ServedAsync(Registry, cancellationToken).ConfigureAwait(false);

        lock (listing)
            return listed?.Union(served) ?? served;
    }

    private WorkspaceMarkup Baseline(WorkspaceMarkup before)
    {
        lock (listing)
            return listed ?? before;
    }

    private async Task AnnouncedAsync(Task<WorkspaceMarkup> advertised, CancellationToken cancellationToken)
    {
        await ReadyAsync().ConfigureAwait(false);

        try
        {
            await AnnounceAsync(await advertised.ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Console.Error.WriteLine("terse: tools/list_changed could not be sent: " + exception.Message);
        }
    }

    private static ImmutableArray<string> TestProjectsOf(LoadedWorkspace loaded) => loaded.Load.Failures.Count is 0
        ? TestScope.TestProjectsOf(loaded.Solution, loaded.Load.TargetFramework is null or { Length: 0 })
        : default;

    internal static async Task<string> SpawnedAsync(
        WorkspaceTarget target,
        string spawns,
        string? detail,
        Func<WorkspaceTarget, CancellationToken, Task<string>> action,
        TimeSpan wait,
        Func<CancellationToken, Task<Result<WorkspaceTarget>>>? requeued,
        CancellationToken cancellationToken)
    {
        if (spawns.Length is 0)
            return await action(target, cancellationToken).ConfigureAwait(false);

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var waited = !ActiveRuns.TryEnter(target.SolutionPath, spawns, detail ?? string.Empty, out _, stop);

        if (waited && await RunMeter.WaitedAsync(ActiveRuns.EnterAsync(target.SolutionPath, spawns, detail ?? string.Empty, stop, wait, cancellationToken)).ConfigureAwait(false) is { } holder)
            return Errors.RunInFlight(spawns, holder, wait).Render();

        try
        {
            var current = waited && requeued is not null ? await requeued(stop.Token).ConfigureAwait(false) : Result.Ok(target);

            return current.IsOk
                ? await action(current.Value, stop.Token).ConfigureAwait(false)
                : current.Error!.Render();
        }
        finally
        {
            ActiveRuns.Leave(target.SolutionPath);
        }
    }

    internal static string Realized(long milliseconds, int drops, TimeSpan droppedAfter) => drops is 0
            ? string.Create(CultureInfo.InvariantCulture, $"compilations=realized in {milliseconds}ms (once per load, not per call)")
            : string.Create(
                CultureInfo.InvariantCulture,
                $"compilations=realized in {milliseconds}ms (again - drop #{drops} released them after {(int)droppedAfter.TotalMinutes}m idle; --idle-minutes, TERSE_IDLE_MINUTES or {IdleLimit.Setting} raises it, 0 keeps them)");

    internal static string Grew(long milliseconds, int realized, int compiled, int total, int drops) => drops is 0
        ? string.Create(CultureInfo.InvariantCulture, $"compilations=realized in {milliseconds}ms ({realized} more of {total} projects, {compiled} compiled now)")
        : string.Create(CultureInfo.InvariantCulture, $"compilations=realized in {milliseconds}ms ({realized} more of {total} projects, {compiled} compiled now; after drop #{drops})");

    private static string Realization(LoadedWorkspace loaded, int before, int compiled, int total, long milliseconds) =>
        before is 0 && compiled == total && loaded.TakeRealizedNotice()
            ? Realized(milliseconds, loaded.Drops, loaded.DroppedAfter)
            : Grew(milliseconds, compiled - before, compiled, total, loaded.Drops);

    internal static string Shared(int others) => others is 0
        ? string.Empty
        : string.Create(CultureInfo.InvariantCulture, $" shared with {others} concurrent call(s) - a project they all need compiles once, so their times overlap and do not add up");

    private static string NotedFromName(string answer, bool fromName, ISymbol symbol) =>
        fromName && !answer.StartsWith("ERROR", StringComparison.Ordinal)
            ? TrailingToken.Appended(answer, "resolved from name: " + SymbolId.From(symbol).Value)
            : answer;

    private static async Task<string> NotedAsync(LoadedWorkspace loaded, Func<Task<string>> action)
    {
        var snapshot = loaded.Solution;
        var total = snapshot.ProjectIds.Count;
        var before = LoadedWorkspace.RealizedProjects(snapshot);

        if (before >= total)
            return await action().ConfigureAwait(false);

        var stopwatch = Stopwatch.StartNew();
        using var realizing = loaded.Realizing.Join();
        var answer = await action().ConfigureAwait(false);
        var compiled = Math.Min(total, Math.Max(LoadedWorkspace.RealizedProjects(snapshot), LoadedWorkspace.RealizedProjects(loaded.Solution)));

        return compiled > before && !answer.StartsWith("ERROR", StringComparison.Ordinal)
            ? TrailingToken.Appended(answer, Realization(loaded, before, compiled, total, stopwatch.ElapsedMilliseconds) + Shared(realizing.Others))
            : answer;
    }

    private sealed record PreloadTarget(string Solution, string Root);

    private PreloadTarget? preloading;

    internal void Preload(Task load, string target)
    {
        preloading = Pending(target);
        Preload(load);
    }

    private static PreloadTarget? Pending(string target)
    {
        var full = Path.GetFullPath(target);

        return File.Exists(full) && Path.GetDirectoryName(full) is { } root
            ? new PreloadTarget(full, root)
            : null;
    }

    private PreloadTarget? Unloaded() =>
        preloading is { } pending && Registry.All().Count is 0 ? pending : null;

    public string? LoadingRoot(string? workspace) =>
        !ready.IsCompleted && Unloaded() is { } pending && Names(workspace, pending) ? pending.Root : null;

    private static bool Names(string? workspace, PreloadTarget pending) =>
        string.IsNullOrWhiteSpace(workspace)
        || Path.GetFileNameWithoutExtension(pending.Solution.AsSpan()).Equals(workspace, StringComparison.OrdinalIgnoreCase)
        || Path.GetFileName(pending.Root.AsSpan()).Equals(workspace, StringComparison.OrdinalIgnoreCase);

    public Task<string> WithRootAsync(string? workspace, Func<string, Task<string>> early, Func<Task<string>> otherwise) =>
        (LoadingRoot(workspace) ?? Path.GetDirectoryName(Registry.Evicted(workspace))) is { } root ? ToolBoundary.RunAsync(() => early(root)) : otherwise();

    private const double QueuedNoteMilliseconds = 2000;

    internal static string Queued(string answer, QueuedPhases phases, ActiveRun? holder)
    {
        if (holder is not { } run)
            return answer;

        RunMeter.Waited(TimeSpan.FromMilliseconds(phases.QueuedMs));

        return phases.QueuedMs < QueuedNoteMilliseconds || answer.StartsWith("ERROR", StringComparison.Ordinal)
            ? answer
            : TrailingToken.Appended(answer, QueuedNote(phases, run));
    }


    private const string QueuedLine = "\nNOTE queued ";
    private readonly Lock listing = new();
    private WorkspaceMarkup? listed;

    internal static string Unqueued(string answer)
    {
        var at = answer.IndexOf(QueuedLine, StringComparison.Ordinal);

        if (at < 0)
            return answer;

        var end = answer.IndexOf('\n', at + 1);

        return end < 0 ? answer[..at] : string.Concat(answer.AsSpan(0, at), answer.AsSpan(end));
    }

    private static string QueuedNote(QueuedPhases phases, ActiveRun run) =>
            string.Create(CultureInfo.InvariantCulture, $"NOTE queued {phases.QueuedMs}ms before this call ran (load={phases.LoadMs}ms resolve={phases.ResolveMs}ms sync={phases.SyncMs}ms reload={phases.ReloadMs}ms; ran={phases.RanMs}ms), while {run.Tool} was in flight on this solution for {(long)ActiveRuns.Age(run).TotalSeconds}s");

    internal async Task<FrozenSet<string>> OutsideAsync(string? workspace, string? project, string?[]? projects, IReadOnlyList<string> written)
    {
        var resolved = Registry.Resolve(workspace, project);

        if (!resolved.IsOk)
            return [];

        using var lease = resolved.Value!;
        var loaded = lease.Workspace;
        var roots = RunRoots(new WorkspaceTarget(loaded.SolutionPath, loaded.Root, ProjectPaths(loaded)), project, projects);

        return await Task.Run(() => RunInputs.Outside(loaded.Solution, roots, written)).ConfigureAwait(false);
    }

    private static string[] RunRoots(WorkspaceTarget target, string? project, string?[]? projects)
    {
        var named = project is { Length: > 0 } ? [project] : projects ?? [];
        string[] roots = [.. named.OfType<string>().Select(target.ResolveProject).Where(root => root.IsOk).Select(root => root.Value!)];

        return roots.Length == named.Length ? roots : [];
    }

    private static ImmutableArray<string> StaleRoots(LoadedWorkspace loaded, string? pathHint, WorkspaceTarget target) =>
        pathHint is { Length: > 0 } && target.ResolveProject(pathHint) is { IsOk: true, Value: { } project }
            ? [project]
            : TestProjectsOf(loaded) is { IsDefaultOrEmpty: false } tests ? tests : [];

    public async Task<string> WithGlobbedWorkspaceAsync(string? workspace, IReadOnlyList<string> globs, Func<LoadedWorkspace, Task<string>> action)
    {
        var started = Stopwatch.GetTimestamp();

        await ready.ConfigureAwait(false);

        return await ToolBoundary.RunAsync(async () =>
        {
            var loaded = Stopwatch.GetTimestamp();
            var resolved = Registry.ResolveSelecting(workspace, semantic: false, candidate => TextSearchService.Selects(candidate, globs));
            var marks = QueueMarks.Unsynced(started, loaded);

            if (!resolved.IsOk)
                return resolved.Error!.Render();

            using var lease = resolved.Value!;
            var holder = Holder(lease.Workspace);

            lease.Workspace.MarkRead();

            return Queued(Noted(await action(lease.Workspace).ConfigureAwait(false), lease.Note), marks.Phases(Stopwatch.GetTimestamp()), holder);
        }).ConfigureAwait(false);
    }

    private static string Noted(string answer, WorkspaceNote? note) =>
        note is { } told && OfferMemo.Changed(told.Name, told.Solution) ? TrailingToken.Appended(answer, told.Text) : answer;
}

public readonly record struct PhaseLatency(string Document, double RealizeMs, double OutlineMs, double GateMs, double DiffMs);
