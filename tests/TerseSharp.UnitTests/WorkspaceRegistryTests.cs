using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class WorkspaceRegistryTests
{
    [Fact]
    public void Resolve_WithNothingLoaded_ReturnsWorkspaceNotLoaded()
    {
        using var registry = new WorkspaceRegistry();

        var result = registry.Resolve(null, null);

        Assert.False(result.IsOk);
        Assert.Equal(TerseErrorCode.WorkspaceNotLoaded, result.Error!.Code);
    }

    [Fact]
    public async Task LoadAsync_TwiceForOnePath_LoadsOnce()
    {
        using var registry = new WorkspaceRegistry();

        var first = await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        var second = await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        Assert.Same(first, second);
        Assert.Single(registry.All());
    }

    [Fact]
    public async Task LoadAsync_FixtureSolution_LoadsProjectsWithoutFailures()
    {
        using var registry = new WorkspaceRegistry();

        var result = await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        Assert.Equal(1, result.ProjectCount);
        Assert.Empty(result.Failures);
        Assert.Contains(
            registry.All()[0].Solution.Projects.Single().Documents,
            document => document.Name is "OrderService.cs");
    }

    [Fact]
    public async Task Unload_AfterLoad_RemovesTheWorkspace()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        Assert.True(registry.Unload(Fixtures.SolutionPath));
        Assert.Empty(registry.All());
    }

    [Fact]
    public async Task Resolve_WithOneWorkspaceLoaded_ReturnsIt()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        var result = registry.Resolve(null, null);

        Assert.True(result.IsOk);
        Assert.Equal(Path.GetFullPath(Fixtures.SolutionPath), result.Value!.Workspace.SolutionPath);

        result.Value!.Dispose();
    }

    [Fact]
    public async Task Unload_WhileALeaseIsHeld_LeavesTheWorkspaceUsable()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        var resolved = registry.Resolve(null, null);

        Assert.True(registry.Unload(Fixtures.SolutionPath));
        Assert.NotEmpty(resolved.Value!.Workspace.Solution.Projects);

        resolved.Value!.Dispose();
    }

    [Fact]
    public async Task Unload_AfterTheLastLeaseIsReleased_DisposesTheWorkspace()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        var resolved = registry.Resolve(null, null);
        var workspace = resolved.Value!.Workspace;

        Assert.True(registry.Unload(Fixtures.SolutionPath));

        resolved.Value!.Dispose();

        Assert.Empty(workspace.Solution.Projects);
    }

    [Fact]
    public async Task LoadAsync_BeyondTheLimit_UnloadsTheLeastRecentlyUsed()
    {
        using var registry = new WorkspaceRegistry(maxWorkspaces: 1);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        await registry.LoadAsync(Fixtures.RazorSolutionPath, TestContext.Current.CancellationToken);

        var loaded = registry.All();

        Assert.Single(loaded);
        Assert.Equal(Path.GetFullPath(Fixtures.RazorSolutionPath), loaded[0].SolutionPath);
    }

    [Fact]
    public async Task LoadAsync_WithinTheLimit_KeepsBothWorkspaces()
    {
        using var registry = new WorkspaceRegistry(maxWorkspaces: 2);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        await registry.LoadAsync(Fixtures.RazorSolutionPath, TestContext.Current.CancellationToken);

        Assert.Equal(2, registry.All().Count);
    }

    [Fact]
    public async Task Unload_AfterLoad_ForgetsTheRazorGeneratedCacheForItsProjects()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.RazorSolutionPath, TestContext.Current.CancellationToken);

        var loaded = registry.All()[0];
        var projects = loaded.Solution.ProjectIds;

        await RazorGeneratedMap.InProjectAsync(loaded.Solution.Projects.First(), TestContext.Current.CancellationToken);

        Assert.True(RazorGeneratedMap.Knows(projects[0]));
        Assert.True(registry.Unload(Fixtures.RazorSolutionPath));
        Assert.False(RazorGeneratedMap.Knows(projects[0]));
    }

    [Fact]
    public async Task DropIdleCompilations_WithTheSweepOff_DropsNothing()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        Assert.Equal(0, registry.DropIdleCompilations(TimeSpan.Zero));
        Assert.False(registry.All()[0].CompilationsDropped);
    }

    [Fact]
    public async Task DropIdleCompilations_WithAWorkspaceYoungerThanTheWindow_DropsNothing()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        Assert.Equal(0, registry.DropIdleCompilations(TimeSpan.FromHours(1)));
    }

    [Fact]
    public async Task DropIdleCompilations_OnAnIdleWorkspace_ReForksTheSolutionAndSaysSo()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        var workspace = registry.All()[0];
        var before = workspace.Solution;

        Assert.Equal(1, registry.DropIdleCompilations(TimeSpan.Zero.Add(TimeSpan.FromTicks(1)), Unpressured));
        Assert.True(workspace.CompilationsDropped);
        Assert.NotSame(before, workspace.Solution);
    }

    [Fact]
    public async Task DropIdleCompilations_LeavesTheWorkspaceUsable()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        registry.DropIdleCompilations(TimeSpan.FromTicks(1));

        var documents = registry.All()[0].Solution.Projects.Single().Documents;

        Assert.NotEmpty(documents);
        Assert.DoesNotContain(documents, document => document.FilePath is null);
    }

    [Fact]
    public async Task DropIdleCompilations_IsNotRepeatedUntilTheWorkspaceIsUsedAgain()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        var workspace = registry.All()[0];
        workspace.LastUsedUtc = DateTimeOffset.UtcNow - TimeSpan.FromSeconds(1);

        Assert.Equal(1, registry.DropIdleCompilations(TimeSpan.FromTicks(1), Unpressured));
        Assert.Equal(0, registry.DropIdleCompilations(TimeSpan.FromTicks(1), Unpressured));

        workspace.Touch();
        workspace.LastUsedUtc = DateTimeOffset.UtcNow - TimeSpan.FromSeconds(1);

        Assert.Equal(1, registry.DropIdleCompilations(TimeSpan.FromTicks(1), Unpressured));
    }

    private const long Unpressured = 0;

    [Fact]
    public async Task DropIdleCompilations_UnderMemoryPressure_DropsOnlyOnceTheMinimumIdleHasPassed()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        Assert.Equal(0, registry.DropIdleCompilations(TimeSpan.FromHours(1), long.MaxValue));
    }

    [Fact]
    public async Task DropIdleCompilations_WhileALeaseIsOutstanding_DropsNothing()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        using var lease = registry.Resolve(null, null).Value!;

        Assert.Equal(0, registry.DropIdleCompilations(TimeSpan.FromTicks(1)));
        Assert.False(registry.All()[0].CompilationsDropped);
    }

    [Fact]
    public async Task TakeDroppedNotice_ReportsTheDropExactlyOnce()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        registry.DropIdleCompilations(TimeSpan.FromTicks(1));

        var workspace = registry.All()[0];

        Assert.True(workspace.TakeDroppedNotice());
        Assert.False(workspace.TakeDroppedNotice());
    }

    [Fact]
    public async Task TakeDroppedNotice_SurvivesTheTouchThatResolvingTheWorkspacePerforms()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        registry.DropIdleCompilations(TimeSpan.FromTicks(1));

        using var lease = registry.Resolve(null, null).Value!;

        Assert.True(lease.Workspace.TakeDroppedNotice());
    }

    [Fact]
    public async Task LoadAsync_WithATargetFramework_RecordsItOnTheLoadResult()
    {
        using var registry = new WorkspaceRegistry();

        var result = await registry.LoadAsync(Fixtures.SolutionPath, "net11.0", TestContext.Current.CancellationToken);

        Assert.Equal("net11.0", result.TargetFramework);
    }

    [Fact]
    public async Task ReloadAsync_KeepsTheTargetFrameworkTheWorkspaceWasLoadedUnder()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, "net11.0", TestContext.Current.CancellationToken);

        var reloaded = await registry.ReloadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        Assert.Equal("net11.0", reloaded.TargetFramework);
        Assert.Equal("net11.0", registry.All()[0].Load.TargetFramework);
    }

    [Fact]
    public async Task LoadAsync_WithADifferentTargetFramework_ReplacesTheWorkspaceInsteadOfLeakingIt()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, "net11.0", TestContext.Current.CancellationToken);

        var first = registry.All()[0];
        var second = await registry.LoadAsync(Fixtures.SolutionPath, null, TestContext.Current.CancellationToken);

        Assert.Single(registry.All());
        Assert.Null(second.TargetFramework);
        Assert.NotSame(first, registry.All()[0]);
        Assert.False(first.DropCompilations());
    }

    [Fact]
    public async Task LoadAsync_WithTheSameTargetFramework_ReusesTheLoadedWorkspace()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, "net11.0", TestContext.Current.CancellationToken);

        var first = registry.All()[0];

        await registry.LoadAsync(Fixtures.SolutionPath, "net11.0", TestContext.Current.CancellationToken);

        Assert.Same(first, registry.All()[0]);
    }

    [Fact]
    public async Task TakeDroppedNotice_IsNotCarriedPastTheCallThatFollowsTheDrop()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        registry.DropIdleCompilations(TimeSpan.FromTicks(1));

        using (var first = registry.Resolve(null, null).Value!)
            Assert.True(first.Workspace.TakeDroppedNotice());

        using var second = registry.Resolve(null, null).Value!;

        Assert.False(second.Workspace.TakeDroppedNotice());
    }

    [Fact]
    public async Task TakeDroppedNotice_IsNotConsumedByAResolveThatCannotReRealizeCompilations()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        registry.DropIdleCompilations(TimeSpan.FromTicks(1));

        using (var reader = registry.Resolve(null, null, semantic: false).Value!)
            Assert.True(reader.Workspace.CompilationsDropped);

        using var semantic = registry.Resolve(null, null, semantic: true).Value!;

        Assert.True(semantic.Workspace.TakeDroppedNotice());
    }

    [Fact]
    public async Task GeneratorRanAsync_SkipsEveryProjectThatDeclaresNoRazorAdditionalDocument()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        var workspace = registry.All()[0];

        RazorGeneratedMap.Forget();

        Assert.False(await RazorGeneratedMap.GeneratorRanAsync(workspace, TestContext.Current.CancellationToken));
        Assert.DoesNotContain(
            workspace.Solution.Projects,
            project => RazorGeneratedMap.Knows(project.Id));
    }

    [Fact]
    public async Task Unload_WithoutReclaim_CarriesTheChangeEpochIntoTheNextLoad()
    {
        using var registry = new WorkspaceRegistry();
        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        DateTimeOffset epoch;

        using (var lease = registry.Resolve(null, null).Value!)
            epoch = lease.Workspace.ChangedSinceUtc;

        Assert.True(registry.Unload(Fixtures.SolutionPath, reclaim: false));
        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        using var reloaded = registry.Resolve(null, null).Value!;

        Assert.Equal(epoch, reloaded.Workspace.ChangedSinceUtc);
        Assert.True(reloaded.Workspace.LoadedUtc > epoch);
    }

    [Fact]
    public async Task Unload_WithReclaim_StartsTheNextLoadOnAFreshChangeEpoch()
    {
        using var registry = new WorkspaceRegistry();
        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        DateTimeOffset epoch;

        using (var lease = registry.Resolve(null, null).Value!)
            epoch = lease.Workspace.ChangedSinceUtc;

        Assert.True(registry.Unload(Fixtures.SolutionPath));
        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        using var reloaded = registry.Resolve(null, null).Value!;

        Assert.True(reloaded.Workspace.ChangedSinceUtc > epoch);
    }

    [Fact]
    public async Task DocumentScope_AfterALockDrivenReload_StillReportsAFileTouchedBeforeIt()
    {
        using var registry = new WorkspaceRegistry();
        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        string touched;

        using (var lease = registry.Resolve(null, null).Value!)
        {
            touched = lease.Workspace.Solution.Projects
                .SelectMany(project => project.Documents)
                .First(document => document.FilePath is { Length: > 0 })
                .FilePath!;
        }

        var stamp = File.GetLastWriteTimeUtc(touched);
        File.SetLastWriteTimeUtc(touched, DateTime.UtcNow.AddSeconds(1));
        try
        {
            Assert.True(registry.Unload(Fixtures.SolutionPath, reclaim: false));
            await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

            using var reloaded = registry.Resolve(null, null).Value!;
            var changed = DocumentScope.Select(reloaded.Workspace, null, changedOnly: true);

            Assert.Contains(
                changed,
                id => string.Equals(reloaded.Workspace.Solution.GetDocument(id)?.FilePath, touched, StringComparison.Ordinal));
        }
        finally
        {
            File.SetLastWriteTimeUtc(touched, stamp);
        }
    }

    [Fact]
    public async Task Resolve_WithARelativePathHintThatExistsUnderOneRootOnly_PicksThatWorkspace()
    {
        using var registry = new WorkspaceRegistry(maxWorkspaces: 2);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        await registry.LoadAsync(Fixtures.RazorSolutionPath, TestContext.Current.CancellationToken);

        var result = registry.Resolve(null, "notes.md");

        Assert.True(result.IsOk, result.Error?.Message);
        Assert.Equal(Path.GetFullPath(Fixtures.SolutionPath), result.Value!.Workspace.SolutionPath);

        result.Value!.Dispose();
    }

    [Fact]
    public async Task Resolve_WithARelativePathHintUnderNoRoot_StillRefusesRatherThanGuessing()
    {
        using var registry = new WorkspaceRegistry(maxWorkspaces: 2);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        await registry.LoadAsync(Fixtures.RazorSolutionPath, TestContext.Current.CancellationToken);

        var result = registry.Resolve(null, "no-such-file-anywhere.md");

        Assert.False(result.IsOk);
        Assert.Equal(TerseErrorCode.AmbiguousWorkspace, result.Error!.Code);
    }

    [Fact]
    public async Task DropIdleCompilations_UnderMemoryPressure_SparesTheMostRecentlyUsedWorkspaceUntilItsOwnIdleTimeout()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        var workspace = registry.All()[0];

        workspace.LastUsedUtc = DateTimeOffset.UtcNow - TimeSpan.FromMinutes(2);

        Assert.Equal(0, registry.DropIdleCompilations(TimeSpan.FromHours(1), long.MaxValue));
        Assert.False(workspace.CompilationsDropped);
        Assert.Equal(1, registry.DropIdleCompilations(TimeSpan.FromMinutes(1), long.MaxValue));
        Assert.Equal(1, workspace.Drops);
    }

    [Theory]
    [InlineData(68719476736L, 60000000000L, 61847529062L, 17179869184L)]
    [InlineData(68719476736L, 66000000000L, 61847529062L, 2147483648L)]
    public void UnderPressure_WhenTheMachineIsNearlyFull_IsTrueWhereThreeFifthsOfTotalRamWouldNeverBeReached(
        long totalBytes,
        long loadBytes,
        long highLoadBytes,
        long managedBytes)
    {
        Assert.True(WorkspaceRegistry.UnderPressure(totalBytes, loadBytes, highLoadBytes, managedBytes));
        Assert.True(managedBytes < WorkspaceRegistry.Pressure(totalBytes));
    }

    [Theory]
    [InlineData(0L, 2147483648L)]
    [InlineData(1073741824L, 2147483648L)]
    [InlineData(68719476736L, 41231686041L)]
    public void Pressure_ScalesToSixtyPercentOfAvailableMemory_WithTwoGigabytesAsTheFloor(long available, long expected) =>
        Assert.Equal(expected, WorkspaceRegistry.Pressure(available));

    [Fact]
    public async Task DropIdleCompilations_WhileACallIsBeingServedOrWasServedWithinTheWindow_DropsNothing()
    {
        using var registry = new WorkspaceRegistry(watch: false);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        registry.All()[0].LastUsedUtc = DateTimeOffset.UtcNow.AddHours(-2);

        using (registry.Serve())
            Assert.Equal(0, registry.DropIdleCompilations(TimeSpan.FromMinutes(15), Unpressured));

        Assert.Equal(0, registry.DropIdleCompilations(TimeSpan.FromMinutes(15), Unpressured));
        Assert.Equal(1, registry.DropIdleCompilations(TimeSpan.FromTicks(1), Unpressured));
    }

    [Fact]
    public async Task Resolve_ByAPathARootHoldsAndAProjectLoadOnlyReferences_PicksTheWorkspaceWhoseRootHoldsIt()
    {
        using var registry = new WorkspaceRegistry(watch: false);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        await registry.LoadAsync(Fixtures.TestProjectPath, TestContext.Current.CancellationToken);

        var source = Path.Combine(Path.GetDirectoryName(Fixtures.SolutionPath)!, "src", "Fixture.Trading", "OrderService.cs");

        using var lease = registry.Resolve(null, source).Value!;

        Assert.Equal(Fixtures.SolutionPath, lease.Workspace.SolutionPath, ignoreCase: true);
        Assert.True(registry.All().Single(workspace => workspace != lease.Workspace).Contains(source));
    }

    [Fact]
    public async Task Resolve_WithTwoWorkspacesAndAWorkingDirectoryOutsideEveryRoot_FallsBackInsteadOfThrowing()
    {
        using var registry = new WorkspaceRegistry(watch: false);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        await registry.LoadAsync(Fixtures.TestProjectPath, TestContext.Current.CancellationToken);

        var elsewhere = Path.GetTempPath();
        var bound = registry.Resolve(null, null, semantic: false, elsewhere);

        using var unbound = registry.ResolveUnbound(null, elsewhere).Value!;

        Assert.False(bound.IsOk);
        Assert.StartsWith("ERROR AmbiguousWorkspace", bound.Error!.Render(), StringComparison.Ordinal);
        Assert.Contains(unbound.Workspace, registry.All());
    }

    [Fact]
    public void Tier_WhenTwoWorktreesShareTheSolutionNameAndTheHintNamesOneWorktree_RanksThatWorktreeFirst()
    {
        var main = Path.Combine(Path.GetTempPath(), "TerseSharp");
        var other = Path.Combine(main, ".claude", "worktrees", "oldhead");

        var named = WorkspaceRegistry.Tier(Path.Combine(main, "TerseSharp.slnx"), main, "TerseSharp", "TerseSharp");
        var unnamed = WorkspaceRegistry.Tier(Path.Combine(other, "TerseSharp.slnx"), other, "oldhead", "TerseSharp");

        Assert.InRange(named, 0, unnamed - 1);
    }

    [Fact]
    public void Tier_WhenTwoWorktreesShareTheSolutionNameAndTheHintNamesNeither_KeepsThemTied()
    {
        var first = Path.Combine(Path.GetTempPath(), "alpha");
        var second = Path.Combine(Path.GetTempPath(), "beta");

        Assert.Equal(
            WorkspaceRegistry.Tier(Path.Combine(first, "App.slnx"), first, "alpha", "App"),
            WorkspaceRegistry.Tier(Path.Combine(second, "App.slnx"), second, "beta", "App"));
    }

    [Fact]
    public void Tier_ForAHintThatIsOneSolutionsStemAndAnotherWorktreesName_StillRanksTheSolutionStemFirst()
    {
        var first = Path.Combine(Path.GetTempPath(), "x");
        var second = Path.Combine(Path.GetTempPath(), "y");

        var stem = WorkspaceRegistry.Tier(Path.Combine(first, "App.slnx"), first, "x", "App");
        var worktree = WorkspaceRegistry.Tier(Path.Combine(second, "Other.slnx"), second, "App", "App");

        Assert.InRange(stem, 0, worktree - 1);
    }

    [Fact]
    public async Task Warm_OnTheFirstSemanticCallAfterADrop_RealizesEveryProjectInTheBackgroundOnce()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        Assert.Equal(1, registry.DropIdleCompilations(TimeSpan.FromTicks(1), Unpressured));

        var workspace = registry.All()[0];
        Assert.Equal(0, LoadedWorkspace.RealizedProjects(workspace.Solution));

        using (registry.Resolve(null, null, semantic: true).Value!)
            workspace.Warm(static () => false);

        var warming = workspace.Warming;
        await warming;
        workspace.Warm(static () => false);

        Assert.Equal(workspace.Solution.ProjectIds.Count, LoadedWorkspace.RealizedProjects(workspace.Solution));
        Assert.Same(warming, workspace.Warming);
    }

    [Fact]
    public async Task Warm_WithNoDropSinceTheLastSemanticCall_StartsNothing()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        using var lease = registry.Resolve(null, null, semantic: true).Value!;
        lease.Workspace.Warm(static () => false);

        Assert.Same(Task.CompletedTask, lease.Workspace.Warming);
    }

    [Fact]
    public async Task Warm_AfterAResolveThatCannotReRealizeCompilations_StartsNothing()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        registry.DropIdleCompilations(TimeSpan.FromTicks(1), Unpressured);

        using var reader = registry.Resolve(null, null, semantic: false).Value!;
        reader.Workspace.Warm(static () => false);

        Assert.Same(Task.CompletedTask, reader.Workspace.Warming);
    }

    [Fact]
    public async Task Warm_UnderMemoryPressure_StartsNothingUntilACallFindsThePressureGone()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        registry.DropIdleCompilations(TimeSpan.FromTicks(1), Unpressured);

        using var lease = registry.Resolve(null, null, semantic: true).Value!;
        var workspace = lease.Workspace;

        workspace.Warm(static () => true);
        Assert.Same(Task.CompletedTask, workspace.Warming);
        Assert.Equal(0, LoadedWorkspace.RealizedProjects(workspace.Solution));

        workspace.Warm(static () => false);
        await workspace.Warming;

        Assert.Equal(workspace.Solution.ProjectIds.Count, LoadedWorkspace.RealizedProjects(workspace.Solution));
    }

    [Fact]
    public async Task DropCompilations_WhileWarming_LeavesTheNewSolutionUncompiled()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        registry.DropIdleCompilations(TimeSpan.FromTicks(1), Unpressured);

        var workspace = registry.All()[0];

        using (registry.Resolve(null, null, semantic: true).Value!)
            workspace.Warm(static () => false);

        Assert.True(workspace.DropCompilations());
        await workspace.Warming;

        Assert.Equal(0, LoadedWorkspace.RealizedProjects(workspace.Solution));
    }

    [Fact]
    public async Task Unload_WhileWarming_EndsTheWarmingWithoutThrowingAndRefusesANewOne()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        registry.DropIdleCompilations(TimeSpan.FromTicks(1), Unpressured);

        var workspace = registry.All()[0];

        using (registry.Resolve(null, null, semantic: true).Value!)
            workspace.Warm(static () => false);

        var warming = workspace.Warming;
        Assert.True(registry.Unload(Fixtures.SolutionPath, reclaim: false));
        await warming;
        workspace.Warm(static () => false);

        Assert.True(warming.IsCompletedSuccessfully);
        Assert.Same(warming, workspace.Warming);
    }

    [Fact]
    public async Task Unloaded_ForASiblingOfALoadedRootHoldingOneSolution_NamesThatSolutionAndNotItsProject()
    {
        var parent = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "terse-i750-" + Guid.NewGuid().ToString("N"))).FullName;
        var root = Directory.CreateDirectory(Path.Combine(parent, "Repo")).FullName;
        var sibling = Directory.CreateDirectory(Path.Combine(parent, "Repo-XT-18592")).FullName;
        await File.WriteAllTextAsync(Path.Combine(sibling, "Repo.slnx"), "<Solution />", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(sibling, "Repo.csproj"), "<Project />", TestContext.Current.CancellationToken);

        try
        {
            string[] expected = [Path.Combine(sibling, "Repo.slnx")];

            Assert.Equal(expected, WorkspaceRegistry.Unloaded([root], "Repo-XT-18592"));
        }
        finally
        {
            Directory.Delete(parent, recursive: true);
        }
    }

    [Fact]
    public async Task Unloaded_ForAnAbsoluteDirectoryHoldingTwoSolutions_NamesBothInOrdinalOrder()
    {
        var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "terse-i750-" + Guid.NewGuid().ToString("N"))).FullName;
        await File.WriteAllTextAsync(Path.Combine(directory, "B.slnx"), "<Solution />", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(directory, "A.sln"), string.Empty, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(directory, "notes.txt"), string.Empty, TestContext.Current.CancellationToken);

        try
        {
            string[] expected = [Path.Combine(directory, "A.sln"), Path.Combine(directory, "B.slnx")];

            Assert.Equal(expected, WorkspaceRegistry.Unloaded([Path.Combine(Path.GetTempPath(), "elsewhere")], directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Unloaded_ForADirectoryWithNoSolutionButAProject_NamesTheProject()
    {
        var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "terse-i750-" + Guid.NewGuid().ToString("N"))).FullName;
        await File.WriteAllTextAsync(Path.Combine(directory, "Only.csproj"), "<Project />", TestContext.Current.CancellationToken);

        try
        {
            string[] expected = [Path.Combine(directory, "Only.csproj")];

            Assert.Equal(expected, WorkspaceRegistry.Unloaded([], directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("terse-no-such-sibling-i750")]
    [InlineData("Repo*")]
    [InlineData("Re?o")]
    public void Unloaded_ForAHintNamingNoDirectoryOrCarryingAWildcard_NamesNothing(string hint) =>
        Assert.Empty(WorkspaceRegistry.Unloaded([Path.Combine(Path.GetTempPath(), "Repo")], hint));

    [Fact]
    public void WorkspaceNotFound_WithAnUnloadedSolution_NamesLoadWorkspaceAndTheRootTools()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Repo-XT-1");
        var solution = Path.Combine(directory, "Repo.slnx");

        var error = Errors.WorkspaceNotFound("Repo-XT-1", ["Repo.slnx (Repo) -> C:/Repo/Repo.slnx"], [solution]);

        Assert.Equal(TerseErrorCode.WorkspaceNotFound, error.Code);
        Assert.Equal(
            "it is not loaded - load_workspace path=" + solution + " loads it; find_files, search_text, search_regex and changed_files answer it without a load with root=" + directory + "; loaded: Repo.slnx (Repo) -> C:/Repo/Repo.slnx",
            error.Remedy);
    }

    [Fact]
    public void WorkspaceNotFound_WithNothingUnloadedNearby_KeepsTheLoadedListAsItsWholeRemedy()
    {
        var error = Errors.WorkspaceNotFound("nope", ["A.slnx (A) -> C:/A/A.slnx"], []);

        Assert.Equal("loaded: A.slnx (A) -> C:/A/A.slnx", error.Remedy);
    }

    [Fact]
    public async Task Resolve_WithAHintNamingAnUnloadedDirectoryHoldingASolution_NamesLoadWorkspaceForIt()
    {
        using var registry = new WorkspaceRegistry(maxWorkspaces: 2);
        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        var unloaded = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "terse-i750-" + Guid.NewGuid().ToString("N"))).FullName;
        var solution = Path.Combine(unloaded, "Probe.slnx");
        await File.WriteAllTextAsync(solution, "<Solution />", TestContext.Current.CancellationToken);

        try
        {
            var result = registry.Resolve(unloaded, null);

            Assert.False(result.IsOk);
            Assert.Equal(TerseErrorCode.WorkspaceNotFound, result.Error!.Code);
            Assert.StartsWith("it is not loaded - load_workspace path=" + solution + " loads it;", result.Error.Remedy, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(unloaded, recursive: true);
        }
    }

    [Fact]
    public async Task ResolveSelecting_ForAGlobOnlyTheOuterOfTwoNestedRootsSelects_PicksTheOuterOne()
    {
        using var registry = new WorkspaceRegistry(watch: false);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        await registry.LoadAsync(Fixtures.TestProjectPath, TestContext.Current.CancellationToken);

        var result = registry.ResolveSelecting(null, semantic: false, workspace => TextSearchService.Selects(workspace, ["src/Fixture.Trading/OrderService.cs"]));

        Assert.True(result.IsOk, result.Error?.Message);
        Assert.Equal(Fixtures.SolutionPath, result.Value!.Workspace.SolutionPath, ignoreCase: true);

        result.Value!.Dispose();
    }

    [Fact]
    public async Task ResolveSelecting_ForAGlobBothNestedRootsSelect_StaysAmbiguous()
    {
        using var registry = new WorkspaceRegistry(watch: false);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        await registry.LoadAsync(Fixtures.TestProjectPath, TestContext.Current.CancellationToken);

        var result = registry.ResolveSelecting(null, semantic: false, workspace => TextSearchService.Selects(workspace, ["*.cs"]));

        Assert.False(result.IsOk);
        Assert.Equal(TerseErrorCode.AmbiguousWorkspace, result.Error!.Code);
    }

    [Fact]
    public async Task ResolveSelecting_ForAGlobNoRootSelects_StaysAmbiguous()
    {
        using var registry = new WorkspaceRegistry(maxWorkspaces: 2);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        await registry.LoadAsync(Fixtures.RazorSolutionPath, TestContext.Current.CancellationToken);

        var result = registry.ResolveSelecting(null, semantic: false, workspace => TextSearchService.Selects(workspace, ["no-such-directory/*.cs"]));

        Assert.False(result.IsOk);
        Assert.Equal(TerseErrorCode.AmbiguousWorkspace, result.Error!.Code);
    }

    [Fact]
    public void Detect_ForASolutionAtTheWorktreeRootAndOneBelowIt_RecordsTheRootSoOnlyTheFirstSitsAtIt()
    {
        var root = Path.Combine(Path.GetTempPath(), "terse-worktree-" + Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(Path.Combine(root, ".git"));

        try
        {
            var top = GitContext.Detect(Path.Combine(root, "App.slnx"));
            var nested = GitContext.Detect(Path.Combine(root, "fixtures", "Small", "Small.slnx"));

            Assert.Equal(Path.GetFileName(root), nested.WorktreeName);
            Assert.True(WorkspaceRegistry.SitsAtWorktreeRoot(root, top));
            Assert.False(WorkspaceRegistry.SitsAtWorktreeRoot(Path.Combine(root, "fixtures", "Small"), nested));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Resolve_WithAWorktreeNameTwoSolutionsBelowItsRootShare_StaysAmbiguous()
    {
        using var registry = new WorkspaceRegistry(maxWorkspaces: 2);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        await registry.LoadAsync(Fixtures.RazorSolutionPath, TestContext.Current.CancellationToken);

        var result = registry.Resolve(registry.All()[0].Git.WorktreeName, null);

        Assert.False(result.IsOk);
        Assert.Equal(TerseErrorCode.AmbiguousWorkspace, result.Error!.Code);
    }

    [Fact]
    public void OneCheckout_ForTwoCheckoutsInDifferentParentsThatShareADirectoryName_IsFalse()
    {
        var parent = Path.Combine(Path.GetTempPath(), "terse-checkouts-" + Guid.NewGuid().ToString("N"));
        var first = Path.Combine(parent, "a", "wt");
        var second = Path.Combine(parent, "b", "wt");

        Directory.CreateDirectory(Path.Combine(first, ".git"));
        Directory.CreateDirectory(Path.Combine(second, ".git"));

        try
        {
            var top = GitContext.Detect(Path.Combine(first, "App.slnx"));
            var below = GitContext.Detect(Path.Combine(second, "sub", "Tools.slnx"));
            var sibling = GitContext.Detect(Path.Combine(first, "sub", "Other.slnx"));

            Assert.Equal(top.WorktreeName, below.WorktreeName);
            Assert.False(WorkspaceRegistry.OneCheckout([top, below]));
            Assert.True(WorkspaceRegistry.OneCheckout([top, sibling]));
        }
        finally
        {
            Directory.Delete(parent, recursive: true);
        }
    }

    private const long TwoGigabytes = 2L << 30;

    [Theory]
    [InlineData(68719476736L, 66000000000L, 61847529062L, 2147483647L)]
    [InlineData(68719476736L, 10000000000L, 61847529062L, 17179869184L)]
    public void UnderPressure_BelowTheFloorOrWithRoomToGrow_IsFalse(
        long totalBytes,
        long loadBytes,
        long highLoadBytes,
        long managedBytes) =>
        Assert.False(WorkspaceRegistry.UnderPressure(totalBytes, loadBytes, highLoadBytes, managedBytes));

    [Theory]
    [InlineData(68719476736L, 0L, 1024L, 68719476736L)]
    [InlineData(68719476736L, 68719476736L, 1024L, 68719476736L)]
    [InlineData(68719476736L, 60000000000L, 1024L, 8719477760L)]
    [InlineData(68719476736L, 60000000000L, long.MaxValue, long.MaxValue)]
    public void Headroom_WithoutALoadReadingOrAtTheOverflowEdge_StaysWithinWhatTheGcMayUse(
        long totalBytes,
        long loadBytes,
        long managedBytes,
        long expected) =>
        Assert.Equal(expected, WorkspaceRegistry.Headroom(totalBytes, loadBytes, managedBytes));

    [Fact]
    public void HighLoad_WithoutAThresholdReading_IsFalse() =>
        Assert.False(WorkspaceRegistry.HighLoad(68719476736L, 0L));

    [Fact]
    public async Task DropIdleCompilations_WhileTheSessionIsActiveAndTheHeapGrewByGigabytes_ReclaimsWithoutDroppingAnything()
    {
        using var registry = new WorkspaceRegistry(watch: false);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        registry.Serve().Dispose();

        Assert.Equal(0, registry.DropIdleCompilations(TimeSpan.FromHours(1), 2 * TwoGigabytes, pressured: false));
        Assert.Equal(1, registry.Reclaims);
        Assert.False(registry.All()[0].CompilationsDropped);
    }

    [Fact]
    public async Task DropIdleCompilations_WhileTheSessionIsActiveAndTheHeapIsSmall_ReclaimsNothing()
    {
        using var registry = new WorkspaceRegistry(watch: false);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        registry.Serve().Dispose();

        Assert.Equal(0, registry.DropIdleCompilations(TimeSpan.FromHours(1), TwoGigabytes - 1, pressured: false));
        Assert.Equal(0, registry.Reclaims);
    }

    [Fact]
    public async Task DropIdleCompilations_WhileACallIsInFlight_ReclaimsNothing()
    {
        using var registry = new WorkspaceRegistry(watch: false);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        using var served = registry.Serve();

        Assert.Equal(0, registry.DropIdleCompilations(TimeSpan.FromHours(1), 2 * TwoGigabytes, pressured: false));
        Assert.Equal(0, registry.Reclaims);
    }

    [Fact]
    public async Task DropIdleCompilations_AfterAReclaim_WaitsForTheHeapToGrowAnotherTwoGigabytes()
    {
        using var registry = new WorkspaceRegistry(watch: false);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        registry.Serve().Dispose();

        Assert.Equal(0, registry.DropIdleCompilations(TimeSpan.FromHours(1), 2 * TwoGigabytes, pressured: false));
        Assert.Equal(1, registry.Reclaims);

        Assert.Equal(0, registry.DropIdleCompilations(TimeSpan.FromHours(1), GC.GetTotalMemory(forceFullCollection: false), pressured: false));
        Assert.Equal(1, registry.Reclaims);
    }

    [Fact]
    public async Task DropIdleCompilations_UnderPressureWithNothingDroppable_StillReclaims()
    {
        using var registry = new WorkspaceRegistry(watch: false);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        registry.Serve().Dispose();

        Assert.Equal(0, registry.DropIdleCompilations(TimeSpan.FromHours(1), 2 * TwoGigabytes, pressured: true));
        Assert.Equal(1, registry.Reclaims);
        Assert.False(registry.All()[0].CompilationsDropped);
    }

    [Fact]
    public async Task DropIdleCompilations_WhileACallIsInFlightAndTheHeapGrewByGigabytes_CountsTheReclaimItDeferred()
    {
        using var registry = new WorkspaceRegistry(watch: false);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        using var served = registry.Serve();

        Assert.Equal(0, registry.DropIdleCompilations(TimeSpan.FromHours(1), 2 * TwoGigabytes, pressured: false));
        Assert.Equal(0, registry.Reclaims);
        Assert.Equal(1, registry.DeferredReclaims);
    }

    [Fact]
    public async Task DropIdleCompilations_WhileACallIsInFlightAndTheHeapIsSmall_DefersNothing()
    {
        using var registry = new WorkspaceRegistry(watch: false);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        using var served = registry.Serve();

        Assert.Equal(0, registry.DropIdleCompilations(TimeSpan.FromHours(1), TwoGigabytes - 1, pressured: false));
        Assert.Equal(0, registry.DeferredReclaims);
    }

    [Fact]
    public async Task DropIdleCompilations_WhenItReclaims_CountsNoDeferral()
    {
        using var registry = new WorkspaceRegistry(watch: false);

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        registry.Serve().Dispose();

        Assert.Equal(0, registry.DropIdleCompilations(TimeSpan.FromHours(1), 2 * TwoGigabytes, pressured: false));
        Assert.Equal(1, registry.Reclaims);
        Assert.Equal(0, registry.DeferredReclaims);
    }

    [Fact]
    public async Task CompilerAsync_CalledTwiceOnOneCompilation_DiagnosesItOnceAndSaysSo()
    {
        using var registry = new WorkspaceRegistry();
        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        var project = registry.All()[0].Solution.Projects.First(static candidate => candidate.SupportsCompilation);
        var compilation = await project.GetCompilationAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(compilation);
        Assert.False(SuppressedDiagnostics.Diagnosed(compilation));

        var first = await SuppressedDiagnostics.CompilerAsync(project, compilation, TestContext.Current.CancellationToken);
        var second = await SuppressedDiagnostics.CompilerAsync(project, compilation, TestContext.Current.CancellationToken);

        Assert.True(SuppressedDiagnostics.Diagnosed(compilation));
        Assert.True(first == second);
    }

    [Fact]
    public async Task DropIdleCompilations_OnAnIdleWorkspace_RecordsAnIdleDiscard()
    {
        using var registry = new WorkspaceRegistry();
        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        var workspace = registry.All()[0];

        Assert.Equal(CompilationDiscard.Load, workspace.LastDiscard);
        Assert.Equal(1, registry.DropIdleCompilations(TimeSpan.Zero.Add(TimeSpan.FromTicks(1)), Unpressured));
        Assert.Equal(CompilationDiscard.Idle, workspace.LastDiscard);
    }

    [Fact]
    public async Task Cause_OfASqueezedDropBeforeItsIdleTimeout_IsPressureAndOtherwiseIdle()
    {
        using var registry = new WorkspaceRegistry();
        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        var workspace = registry.All()[0];
        workspace.LastUsedUtc = DateTimeOffset.UtcNow - TimeSpan.FromMinutes(2);

        Assert.Equal(CompilationDiscard.Pressure, WorkspaceRegistry.Cause(workspace, TimeSpan.FromHours(1), squeezed: true));
        Assert.Equal(CompilationDiscard.Idle, WorkspaceRegistry.Cause(workspace, TimeSpan.FromMinutes(1), squeezed: true));
        Assert.Equal(CompilationDiscard.Idle, WorkspaceRegistry.Cause(workspace, TimeSpan.FromHours(1), squeezed: false));
    }

    [Fact]
    public async Task Warm_AfterQueueWarm_DiagnosesTheQueuedProjectsInTheBackground()
    {
        using var registry = new WorkspaceRegistry();
        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        var workspace = registry.All()[0];
        var project = workspace.Solution.Projects.First(static candidate => candidate.SupportsCompilation);

        workspace.QueueWarm([project.Id]);
        workspace.Warm(static () => false);
        await workspace.Warming;

        var warmed = workspace.Solution.GetProject(project.Id);
        Assert.NotNull(warmed);
        Assert.True(warmed.TryGetCompilation(out var compilation));
        Assert.True(SuppressedDiagnostics.Diagnosed(compilation));
    }

    [Fact]
    public async Task Warm_WhenANarrowedEditQueuesItsDependentsAfterADrop_StillRealizesEveryProject()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Path.Combine(Fixtures.RepositoryRoot, "fixtures", "SelectionSolution", "SelectionSolution.slnx"), TestContext.Current.CancellationToken);
        Assert.Equal(1, registry.DropIdleCompilations(TimeSpan.FromTicks(1), Unpressured));

        var workspace = registry.All()[0];
        var core = workspace.Solution.Projects.First(static project => project.Name == "Selection.Core");

        using (registry.Resolve(null, null, semantic: true).Value!)
        {
            workspace.QueueWarm([core.Id]);
            workspace.Warm(static () => false);
        }

        await workspace.Warming;

        Assert.True(workspace.Solution.ProjectIds.Count > 1);
        Assert.Equal(workspace.Solution.ProjectIds.Count, LoadedWorkspace.RealizedProjects(workspace.Solution));
    }

    [Fact]
    public async Task CompilerAsync_WithACancelledToken_CachesNothingAndALaterCallDiagnoses()
    {
        using var registry = new WorkspaceRegistry();
        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        var project = registry.All()[0].Solution.Projects.First(static candidate => candidate.SupportsCompilation);
        var compilation = await project.GetCompilationAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(compilation);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SuppressedDiagnostics.CompilerAsync(project, compilation, new CancellationToken(canceled: true)));
        Assert.False(SuppressedDiagnostics.Diagnosed(compilation));

        await SuppressedDiagnostics.CompilerAsync(project, compilation, TestContext.Current.CancellationToken);

        Assert.True(SuppressedDiagnostics.Diagnosed(compilation));
    }

    [Fact]
    public async Task ReloadAsync_WhileLeaseAllHoldsTheOldWorkspace_LeavesItsIndexesUsable()
    {
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        var leases = registry.LeaseAll();

        await registry.ReloadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        Assert.NotSame(leases[0].Workspace, registry.All()[0]);
        Assert.True(leases[0].Workspace.Indexes.MarkupFamilies().Complete);

        leases[0].Dispose();
    }

    [Fact]
    public async Task Alias_BoundAfterTheLoad_ResolvesCaseInsensitivelyRefusesARivalRootAndIsForgottenOnUnload()
    {
        using var registry = new WorkspaceRegistry();

        var loaded = await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        var full = Path.GetFullPath(loaded.SolutionPath);
        var rival = Path.Combine(Path.GetTempPath(), "Rival.slnx");

        Assert.True(registry.Alias("fx", loaded.SolutionPath));

        using (var lease = registry.Resolve("FX", null).Value!)
            Assert.Equal(full, Path.GetFullPath(lease.Workspace.SolutionPath));

        Assert.Equal(full, registry.AliasHolder("fx", rival));
        Assert.Null(registry.AliasHolder("fx", loaded.SolutionPath));
        Assert.True(registry.Unload(loaded.SolutionPath));

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        Assert.NotNull(registry.Resolve("fx", null).Error);
    }

    [Fact]
    public async Task Alias_AcrossALockReleasingUnloadAndReload_StillResolves()
    {
        using var registry = new WorkspaceRegistry();

        var loaded = await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        Assert.True(registry.Alias("fx", loaded.SolutionPath));
        Assert.True(registry.Unload(loaded.SolutionPath, reclaim: false));

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        using var lease = registry.Resolve("fx", null).Value!;

        Assert.Equal(Path.GetFullPath(loaded.SolutionPath), Path.GetFullPath(lease.Workspace.SolutionPath));
    }
}
