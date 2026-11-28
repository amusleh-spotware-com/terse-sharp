using System.Diagnostics;
using TerseSharp.Core;
using TerseSharp.Server;
using TerseSharp.Server.Tools;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class ToolContextTests
{
    [Fact]
    public void ReadyAsync_WithoutAPreload_IsAlreadyComplete()
    {
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false);

        Assert.True(context.ReadyAsync().IsCompleted);
    }

    [Fact]
    public async Task WithWorkspace_WhileThePreloadIsRunning_WaitsInsteadOfReportingNotLoaded()
    {
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false);
        var preload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        context.Preload(preload.Task);

        var call = context.WithWorkspace(
            null,
            null,
            loaded => loaded.SolutionPath,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(call.IsCompleted);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        preload.SetResult();

        Assert.Equal(Fixtures.SolutionPath, await call);
    }

    [Fact]
    public async Task WithWorkspaceAsync_WhileThePreloadIsRunning_WaitsInsteadOfReportingNotLoaded()
    {
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false);
        var preload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        context.Preload(preload.Task);

        var call = context.WithWorkspaceAsync(
            null,
            null,
            loaded => Task.FromResult(loaded.SolutionPath),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(call.IsCompleted);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        preload.SetResult();

        Assert.Equal(Fixtures.SolutionPath, await call);
    }

    [Fact]
    public async Task WithWorkspace_WhenThePreloadFailed_ReportsNotLoadedRatherThanTheException()
    {
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false);

        context.Preload(Task.FromException(new InvalidOperationException("the solution exploded")));

        var text = await context.WithWorkspace(
            null,
            null,
            loaded => loaded.SolutionPath,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains("WorkspaceNotLoaded", text, StringComparison.Ordinal);
        Assert.Contains("the solution exploded", context.PreloadFailure!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadyAsync_WhenThePreloadIsCancelled_CompletesWithoutThrowing()
    {
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false);

        context.Preload(Task.FromCanceled(new CancellationToken(canceled: true)));

        await context.ReadyAsync();

        Assert.Equal("the workspace preload was cancelled", context.PreloadFailure);
    }

    [Fact]
    public async Task ServedAsync_WhileThePreloadIsRunning_AnswersTheFileScanWithoutWaitingForTheLoad()
    {
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false, new ToolSurface(null, MarkupDerived: true));
        var preload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var scanned = new WorkspaceMarkup(Xaml: true, Razor: false, Resx: false);

        context.Preload(preload.Task, Task.FromResult(scanned), TestContext.Current.CancellationToken);

        var served = context.ServedAsync(TestContext.Current.CancellationToken);

        Assert.True(served.IsCompleted, "tools/list waited for the workspace load instead of answering from the scan");
        Assert.Equal(scanned, await served);

        preload.SetResult();
    }

    [Fact]
    public async Task Preload_WhenTheLoadedSurfaceDiffersFromTheScan_AnnouncesTheToolListMoved()
    {
        var announced = await AnnouncedAfterPreloadAsync(scanned: default);

        Assert.Equal(1, announced);
    }

    [Fact]
    public async Task Preload_WhenTheLoadedSurfaceMatchesTheScan_AnnouncesNothing()
    {
        var announced = await AnnouncedAfterPreloadAsync(scanned: WorkspaceMarkup.Every);

        Assert.Equal(0, announced);
    }

    private static async Task<int> AnnouncedAfterPreloadAsync(WorkspaceMarkup scanned)
    {
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false, new ToolSurface(null, MarkupDerived: true));
        var announced = 0;

        context.ToolsChanged = _ =>
        {
            announced++;

            return Task.CompletedTask;
        };

        context.Preload(Task.CompletedTask, Task.FromResult(scanned), TestContext.Current.CancellationToken);

        await context.Announcement;

        return announced;
    }

    [Fact]
    public async Task WithWorkspaceAsync_WhenTheSyncThrows_StillReleasesTheLease()
    {
        using var files = TemporarySolution.Create();
        using var registry = new WorkspaceRegistry(watch: false);
        using var context = new ToolContext(registry, readOnly: false);

        await registry.LoadAsync(files.SolutionPath, TestContext.Current.CancellationToken);

        var workspace = registry.All()[0];

        workspace.Sync.Notice(files.OrderServicePath);

        var text = await context.WithWorkspaceAsync(
            null,
            null,
            loaded => Task.FromResult(loaded.SolutionPath),
            cancellationToken: new CancellationToken(canceled: true));

        Assert.Contains("ERROR", text, StringComparison.Ordinal);
        Assert.True(registry.Unload(files.SolutionPath));
        Assert.Empty(workspace.Solution.Projects);
    }

    [Fact]
    public async Task MeasureAsync_OverALoadedWorkspace_SplitsThePerCallFloorIntoResolveSyncAndAction()
    {
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        var latency = await context.MeasureAsync(8, TestContext.Current.CancellationToken);

        Assert.Equal(8, latency.Calls);
        Assert.True(latency.ResolveMs is >= 0 and < 100, $"resolveMs={latency.ResolveMs}");
        Assert.True(latency.SyncMs is >= 0 and < 100, $"syncMs={latency.SyncMs}");
        Assert.True(latency.ActionMs >= 0, $"actionMs={latency.ActionMs}");
    }

    [Fact]
    public async Task MeasureAsync_WithNothingLoaded_AnswersZeroWithoutThrowing()
    {
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false);

        var latency = await context.MeasureAsync(3, TestContext.Current.CancellationToken);

        Assert.Equal(3, latency.Calls);
        Assert.Equal(0, latency.SyncMs);
        Assert.Equal(0, latency.ActionMs);
    }

    [Fact]
    public async Task MeasurePhasesAsync_OverALoadedWorkspace_TimesTheOutlineTheCompileGateAndTheGitSpawnSeparately()
    {
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        var phases = await context.MeasurePhasesAsync(TestContext.Current.CancellationToken);

        Assert.EndsWith(".cs", phases.Document, StringComparison.Ordinal);
        Assert.False(Path.IsPathRooted(phases.Document), phases.Document);
        Assert.True(phases.OutlineMs > 0, $"outlineMs={phases.OutlineMs}");
        Assert.True(phases.GateMs > 0, $"gateMs={phases.GateMs}");
        Assert.True(phases.DiffMs > 0, $"diffMs={phases.DiffMs}");
    }

    [Fact]
    public async Task MeasurePhasesAsync_WithNothingLoaded_AnswersZeroWithoutThrowing()
    {
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false);

        var phases = await context.MeasurePhasesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(string.Empty, phases.Document);
        Assert.Equal(0, phases.OutlineMs);
        Assert.Equal(0, phases.GateMs);
        Assert.Equal(0, phases.DiffMs);
    }

    [Fact]
    public async Task MeasurePhasesAsync_WithTwoWorkspacesLoaded_AnswersNothingRatherThanAnUnmeasuredZero()
    {
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        await registry.LoadAsync(Fixtures.RazorSolutionPath, TestContext.Current.CancellationToken);

        var phases = await context.MeasurePhasesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(string.Empty, phases.Document);
        Assert.Equal(0, phases.OutlineMs);
    }

    [Fact]
    public async Task AnnounceAsync_WhenTheServedFamiliesChanged_TellsTheClientTheToolListMoved()
    {
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false, new ToolSurface(null, MarkupDerived: true));
        var announced = 0;

        context.ToolsChanged = _ =>
        {
            announced++;

            return Task.CompletedTask;
        };

        await context.AnnounceAsync(default, TestContext.Current.CancellationToken);
        await context.AnnounceAsync(context.Served(), TestContext.Current.CancellationToken);

        Assert.Equal(1, announced);
    }

    [Fact]
    public async Task AnnounceAsync_WhenTheSurfaceIsNotDerivedFromTheWorkspace_SaysNothing()
    {
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false, new ToolSurface(null, MarkupDerived: false));
        var announced = 0;

        context.ToolsChanged = _ =>
        {
            announced++;

            return Task.CompletedTask;
        };

        await context.AnnounceAsync(default, TestContext.Current.CancellationToken);

        Assert.Equal(0, announced);
    }

    [Fact]
    public async Task WithWorkspaceAsync_OnTheFirstSemanticCallAfterADrop_WarmsEveryProjectOnceItHasAnswered()
    {
        using var registry = new WorkspaceRegistry { Pressured = static () => false };
        using var context = new ToolContext(registry, readOnly: false);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        Assert.Equal(1, registry.DropIdleCompilations(TimeSpan.FromTicks(1), 0));

        var workspace = registry.All()[0];
        var answer = await context.WithWorkspaceAsync(null, null, static _ => Task.FromResult("answered"), cancellationToken: TestContext.Current.CancellationToken);
        await workspace.Warming;

        Assert.Equal("answered", answer);
        Assert.Equal(workspace.Solution.ProjectIds.Count, LoadedWorkspace.RealizedProjects(workspace.Solution));
    }

    [Fact]
    public async Task WithWorkspaceAsync_AfterADropUnderMemoryPressure_AnswersWithoutWarming()
    {
        using var registry = new WorkspaceRegistry { Pressured = static () => true };
        using var context = new ToolContext(registry, readOnly: false);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        registry.DropIdleCompilations(TimeSpan.FromTicks(1), 0);

        var workspace = registry.All()[0];
        var answer = await context.WithWorkspaceAsync(null, null, static _ => Task.FromResult("answered"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("answered", answer);
        Assert.Same(Task.CompletedTask, workspace.Warming);
        Assert.Equal(0, LoadedWorkspace.RealizedProjects(workspace.Solution));
    }

    [Fact]
    public async Task RootOnlyTools_WhileThePreloadIsRunning_AnswerWithoutWaitingAndAsTheLoadedWorkspaceWould()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var solution = await TemporarySolution.CreateRepositoryAsync(cancellationToken);
        await File.AppendAllTextAsync(solution.OrderServicePath, "// I748" + Environment.NewLine, cancellationToken);
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false);
        var preload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        context.Preload(preload.Task, solution.SolutionPath);

        var early = await RootOnlyAnswersAsync(context, cancellationToken).WaitAsync(TimeSpan.FromSeconds(60), cancellationToken);

        await registry.LoadAsync(solution.SolutionPath, cancellationToken);
        preload.SetResult();

        Assert.Equal(await RootOnlyAnswersAsync(context, cancellationToken), early);
        Assert.All(early, answer => Assert.False(answer.StartsWith("ERROR", StringComparison.Ordinal), answer));
        Assert.Contains("OrderService.cs", early[3], StringComparison.Ordinal);
    }

    private static Task<string[]> RootOnlyAnswersAsync(ToolContext context, CancellationToken cancellationToken)
    {
        var files = new FileTools(context);
        var git = new GitTools(context, new ListingMemo());

        return Task.WhenAll(
            files.FindFiles("**/*.cs", cancellationToken: cancellationToken),
            files.SearchText("OrderService", "**/*.cs", workspace: "FixtureSolution", containers: true, cancellationToken: cancellationToken),
            git.History(maxResults: 5, cancellationToken: cancellationToken),
            git.ChangedFiles(cancellationToken: cancellationToken),
            git.DiffText(maxLines: 50, cancellationToken: cancellationToken));
    }

    [Fact]
    public async Task WorkspaceStatus_WhileThePreloadIsRunning_JudgesAGuardAtOnceAndWaitsForTheStatus()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false);
        var status = new WorkspaceTools(context, new ReplayGate(context, new UnchangedRun()));
        var preload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        context.Preload(preload.Task, Fixtures.SolutionPath);

        var judged = await status.WorkspaceStatus(guard: "grep -rn TODO src", cancellationToken: cancellationToken).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        var waiting = status.WorkspaceStatus(cancellationToken: cancellationToken);
        var pending = !waiting.IsCompleted;

        await registry.LoadAsync(Fixtures.SolutionPath, cancellationToken);
        preload.SetResult();

        Assert.StartsWith("guard ", judged, StringComparison.Ordinal);
        Assert.True(pending);
        Assert.Contains("FixtureSolution", await waiting, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithRootAsync_WhenAnotherWorkspaceIsNamedOrThePreloadFinished_TakesTheLoadedPath()
    {
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false);
        var preload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        context.Preload(preload.Task, Fixtures.SolutionPath);

        var named = await context.WithRootAsync("SomeOtherSolution", root => Task.FromResult(root), () => Task.FromResult("loaded"));

        preload.SetResult();
        await context.ReadyAsync();

        Assert.Equal("loaded", named);
        Assert.Equal("loaded", await context.WithRootAsync(null, root => Task.FromResult(root), () => Task.FromResult("loaded")));
    }

    [Fact]
    public void Queued_ForAShortWait_LeavesTheAnswerAlone()
    {
        var holder = new ActiveRun("run_tests", "", Stopwatch.GetTimestamp());

        var answer = ToolContext.Queued("3 symbols", new QueuedPhases(0, 0, 1999, 0, 0), holder);

        Assert.Equal("3 symbols", answer);
    }

    [Fact]
    public void Queued_WhileABuildOrTestRunIsInFlight_NamesItAndItsAge()
    {
        var holder = new ActiveRun("run_tests", "", Stopwatch.GetTimestamp() - (Stopwatch.Frequency * 38));

        var answer = ToolContext.Queued("3 symbols", new QueuedPhases(5, 1, 4100, 94, 350), holder);

        Assert.Equal("3 symbols\nNOTE queued 4200ms before this call ran (load=5ms resolve=1ms sync=4100ms reload=94ms; ran=350ms), while run_tests was in flight on this solution for 38s", answer);
    }

    [Fact]
    public void Queued_WithNothingInFlight_LeavesTheAnswerAloneBecauseTheLoadIsReportedElsewhere()
    {
        var answer = ToolContext.Queued("3 symbols", new QueuedPhases(0, 0, 2500, 0, 0), null);

        Assert.Equal("3 symbols", answer);
    }

    [Fact]
    public void Queued_ForARefusal_NeverAppendsANote()
    {
        var answer = ToolContext.Queued("ERROR SymbolNotFound: x", new QueuedPhases(0, 0, 9000, 0, 0), new ActiveRun("build", "", Stopwatch.GetTimestamp()));

        Assert.Equal("ERROR SymbolNotFound: x", answer);
    }

    [Fact]
    public void Queued_ForAnAnswerEndingInARetryToken_PutsTheNoteAboveTheToken()
    {
        var holder = new ActiveRun("run_tests", "", Stopwatch.GetTimestamp() - (Stopwatch.Frequency * 38));

        var answer = ToolContext.Queued("1 files changed\nretryWith=r4 applies this preview", new QueuedPhases(5, 1, 4100, 94, 350), holder);

        Assert.Equal("1 files changed\nNOTE queued 4200ms before this call ran (load=5ms resolve=1ms sync=4100ms reload=94ms; ran=350ms), while run_tests was in flight on this solution for 38s\nretryWith=r4 applies this preview", answer);
    }

    [Theory]
    [InlineData("3 diagnostics\nNOTE queued 4200ms before this call ran, while build was in flight on this solution for 9s", "3 diagnostics")]
    [InlineData("3 diagnostics\nNOTE queued 4200ms before this call ran, while build was in flight on this solution for 9s\nnext: gate", "3 diagnostics\nnext: gate")]
    [InlineData("3 diagnostics\nnext: gate", "3 diagnostics\nnext: gate")]
    public void Unqueued_DropsOnlyTheQueuedLine_SoAReplayNeverRepeatsAWaitThatIsOver(string answer, string remembered) => Assert.Equal(remembered, ToolContext.Unqueued(answer));

    [Fact]
    public void Queued_ForAShortWaitBeforeALongCall_LeavesTheAnswerAloneBecauseTheCallsOwnRunIsNotQueueing()
    {
        var holder = new ActiveRun("run_tests", "", Stopwatch.GetTimestamp());

        var answer = ToolContext.Queued("3 symbols", new QueuedPhases(0, 0, 1000, 0, 9000), holder);

        Assert.Equal("3 symbols", answer);
    }

    [Fact]
    public void Phases_SplitTheWaitAtEveryMark_AndCountTheCallItselfAfterTheLast()
    {
        var millisecond = Stopwatch.Frequency / 1000;
        var start = Stopwatch.GetTimestamp();
        var marks = new QueueMarks(start, start + (5 * millisecond), start + (6 * millisecond), start + (4106 * millisecond), start + (4200 * millisecond));

        var phases = marks.Phases(start + (4550 * millisecond));

        Assert.Equal(new QueuedPhases(5, 1, 4100, 94, 350), phases);
        Assert.Equal(4200, phases.QueuedMs);
    }

    [Fact]
    public void Unsynced_ForACallThatNeverSyncs_ChargesNothingToSyncOrReload()
    {
        var millisecond = Stopwatch.Frequency / 1000;
        var start = Stopwatch.GetTimestamp() - (3000 * millisecond);
        var marks = QueueMarks.Unsynced(start, start + (2000 * millisecond));

        var phases = marks.Phases(marks.Reloaded);

        Assert.Equal((2000L, 0L, 0L, 0L), (phases.LoadMs, phases.SyncMs, phases.ReloadMs, phases.RanMs));
        Assert.InRange(phases.ResolveMs, 1000L, 60_000L);
    }

    [Fact]
    public async Task ReadsAndListings_WhileThePreloadIsRunning_AnswerWithoutWaitingAndAsTheLoadedWorkspaceWould()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var solution = await TemporarySolution.CreateRepositoryAsync(cancellationToken);
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false);
        var preload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        context.Preload(preload.Task, solution.SolutionPath);

        var early = await ReadAndListAnswersAsync(context, cancellationToken).WaitAsync(TimeSpan.FromSeconds(60), cancellationToken);

        await registry.LoadAsync(solution.SolutionPath, cancellationToken);
        preload.SetResult();

        Assert.Equal(await ReadAndListAnswersAsync(context, cancellationToken), early);
        Assert.All(early, answer => Assert.False(answer.StartsWith("ERROR", StringComparison.Ordinal), answer));
        Assert.Contains("OrderService.cs", early[3], StringComparison.Ordinal);
        Assert.Contains("OrderService.cs", early[5], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_OfAnAbsoluteCsPathWhileThePreloadIsRunning_AnswersTheOutlineTheLoadedWorkspaceWould()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var solution = await TemporarySolution.CreateRepositoryAsync(cancellationToken);
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false);
        var preload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        context.Preload(preload.Task, solution.SolutionPath);

        var pending = new FileTools(context).ReadText(solution.OrderServicePath, cancellationToken: cancellationToken);

        await registry.LoadAsync(solution.SolutionPath, cancellationToken);
        preload.SetResult();

        var answer = await pending.WaitAsync(TimeSpan.FromSeconds(60), cancellationToken);

        Assert.Contains("OrderService.Submit", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("outside-workspace", answer, StringComparison.Ordinal);
    }

    private static Task<string[]> ReadAndListAnswersAsync(ToolContext context, CancellationToken cancellationToken)
    {
        var files = new FileTools(context);

        return Task.WhenAll(
            files.ReadText("notes.md", cancellationToken: cancellationToken),
            files.ReadText(paths: ["appsettings.json", "global.json"], cancellationToken: cancellationToken),
            files.ReadText("src/Fixture.Trading/OrderService.cs", lines: "1-5", cancellationToken: cancellationToken),
            files.FindFiles("**/*.cs", tracked: true, cancellationToken: cancellationToken),
            files.FindFiles(globs: ["*.json", "**/*.csproj"], cancellationToken: cancellationToken),
            files.FindFiles(globs: ["*.md", "**/OrderService.cs"], tracked: true, cancellationToken: cancellationToken));
    }

    [Fact]
    public async Task AnnounceAsync_AfterAListingThatAlreadyShowedEveryFamily_SaysNothing()
    {
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false, new ToolSurface(null, MarkupDerived: true));
        var preload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var announced = 0;

        context.Preload(preload.Task, Task.FromResult(WorkspaceMarkup.Every), TestContext.Current.CancellationToken);

        var shown = await context.ListedAsync(TestContext.Current.CancellationToken);

        preload.SetResult();
        await context.Announcement;

        context.ToolsChanged = _ =>
        {
            announced++;

            return Task.CompletedTask;
        };

        await context.AnnounceAsync(default, TestContext.Current.CancellationToken);

        Assert.Equal(WorkspaceMarkup.Every, shown);
        Assert.Equal(0, announced);
    }

    [Fact]
    public async Task AnnounceAsync_WhenTheServedFamiliesGrowPastWhatWasListed_Announces()
    {
        using var registry = new WorkspaceRegistry();
        using var context = new ToolContext(registry, readOnly: false, new ToolSurface(null, MarkupDerived: true));
        var preload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var scanned = new WorkspaceMarkup(Xaml: true, Razor: false, Resx: false);
        var announced = 0;

        context.Preload(preload.Task, Task.FromResult(scanned), TestContext.Current.CancellationToken);

        var shown = await context.ListedAsync(TestContext.Current.CancellationToken);

        preload.SetResult();
        await context.Announcement;

        context.ToolsChanged = _ =>
        {
            announced++;

            return Task.CompletedTask;
        };

        await context.AnnounceAsync(WorkspaceMarkup.Every, TestContext.Current.CancellationToken);

        Assert.Equal(scanned, shown);
        Assert.Equal(1, announced);
    }

    [Fact]
    public async Task SpawnedAsync_WhenItQueuedBehindAnInFlightRun_RunsOnTheTargetReselectedAfterEntering()
    {
        var solution = Path.Combine(Path.GetTempPath(), "terse-requeued-" + Guid.NewGuid().ToString("N") + ".slnx");
        var queued = new WorkspaceTarget(solution, Path.GetTempPath(), TestProjects: ["Queued.Tests.csproj"]);
        var reselected = queued with { TestProjects = ["Reselected.Tests.csproj"] };
        using var holder = new CancellationTokenSource();
        var reselections = 0;
        string[] ran = [];

        Assert.True(ActiveRuns.TryEnter(solution, "build", string.Empty, out _, holder));

        var call = ToolContext.SpawnedAsync(
            queued,
            "run_tests",
            null,
            (target, _) =>
            {
                ran = [.. target.TestProjects];
                return Task.FromResult("ran");
            },
            TimeSpan.FromMinutes(5),
            _ =>
            {
                reselections++;
                return Task.FromResult(Result.Ok(reselected));
            },
            CancellationToken.None);

        Assert.False(call.IsCompleted);
        ActiveRuns.Leave(solution);

        Assert.Equal("ran", await call);
        Assert.Equal(1, reselections);
        Assert.Equal("Reselected.Tests.csproj", Assert.Single(ran));
    }

    [Fact]
    public async Task SpawnedAsync_WhenNothingIsInFlight_NeverReselectsTheTarget()
    {
        var solution = Path.Combine(Path.GetTempPath(), "terse-unqueued-" + Guid.NewGuid().ToString("N") + ".slnx");
        var target = new WorkspaceTarget(solution, Path.GetTempPath(), TestProjects: ["Queued.Tests.csproj"]);
        var reselections = 0;
        string[] ran = [];

        var answer = await ToolContext.SpawnedAsync(
            target,
            "run_tests",
            null,
            (entered, _) =>
            {
                ran = [.. entered.TestProjects];
                return Task.FromResult("ran");
            },
            TimeSpan.Zero,
            _ =>
            {
                reselections++;
                return Task.FromResult(Result.Ok(target));
            },
            CancellationToken.None);

        Assert.Equal("ran", answer);
        Assert.Equal(0, reselections);
        Assert.Equal("Queued.Tests.csproj", Assert.Single(ran));
        Assert.Null(ActiveRuns.Holding(solution));
    }

    [Fact]
    public async Task SpawnedAsync_WhenItQueuedBehindAnInFlightRun_RunsTheActionOnlyOnceItHoldsTheSolution()
    {
        var solution = Path.Combine(Path.GetTempPath(), "terse-held-" + Guid.NewGuid().ToString("N") + ".slnx");
        var target = new WorkspaceTarget(solution, Path.GetTempPath());
        using var holder = new CancellationTokenSource();
        string? heldBy = null;

        Assert.True(ActiveRuns.TryEnter(solution, "build", string.Empty, out _, holder));

        var call = ToolContext.SpawnedAsync(
            target,
            "run_tests",
            "noBuild=true",
            (_, _) =>
            {
                heldBy = ActiveRuns.Holding(solution)?.Tool;
                return Task.FromResult("ran");
            },
            TimeSpan.FromMinutes(5),
            null,
            CancellationToken.None);

        Assert.False(call.IsCompleted);
        Assert.Null(heldBy);
        ActiveRuns.Leave(solution);

        Assert.Equal("ran", await call);
        Assert.Equal("run_tests", heldBy);
    }
}
