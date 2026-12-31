using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class WorkspaceEvictionTests
{
    [Fact]
    public async Task LoadAsync_OfAPathTheLimitEvicted_NamesWhenAndByWhichLoadItWasEvicted()
    {
        using var registry = new WorkspaceRegistry(maxWorkspaces: 1, watch: false);

        var first = await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        await registry.LoadAsync(Fixtures.RazorSolutionPath, TestContext.Current.CancellationToken);
        var evicted = await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        var resident = await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        Assert.Null(first.Eviction);
        Assert.Equal(Path.GetFullPath(Fixtures.RazorSolutionPath), evicted.Eviction?.EvictedBy);
        Assert.Equal(1, evicted.Eviction?.Capacity);
        Assert.Null(resident.Eviction);
        Assert.Null(registry.All()[0].Load.Eviction);
    }

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 1)]
    public async Task LoadAsync_PastTheLimit_KeepsTheSpareSolutionOnlyWhileTheMachineHasRoom(bool room, int kept)
    {
        using var registry = new WorkspaceRegistry(maxWorkspaces: 1, watch: false) { Spare = 1, HasRoom = () => room };

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        var second = await registry.LoadAsync(Fixtures.RazorSolutionPath, TestContext.Current.CancellationToken);

        Assert.Equal(kept, registry.All().Count);
        Assert.Equal(room, second.Displaced is null);
    }

    [Fact]
    public async Task YieldSpareAsync_WithASolutionPastTheLimit_UnloadsTheLeastRecentlyUsedOnceAndRemembersIt()
    {
        using var registry = new WorkspaceRegistry(maxWorkspaces: 1, watch: false) { Spare = 1, HasRoom = static () => WorkspaceRegistry.IsRoomy(32, 8) };
        var incoming = Path.GetFullPath(Path.Join(Fixtures.RepositoryRoot, "Incoming.slnx"));

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        await registry.LoadAsync(Fixtures.RazorSolutionPath, TestContext.Current.CancellationToken);

        Assert.True(await registry.YieldSpareAsync(incoming, TestContext.Current.CancellationToken));
        Assert.Equal(Path.GetFullPath(Fixtures.RazorSolutionPath), Assert.Single(registry.All()).SolutionPath);
        Assert.False(await registry.YieldSpareAsync(incoming, TestContext.Current.CancellationToken));

        var again = await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);

        Assert.Equal(incoming, again.Eviction?.EvictedBy);
        Assert.Equal(1, again.Eviction?.Capacity);
    }

    [Fact]
    public async Task LoadAsync_AfterASpareSolutionWasYieldedForIt_NamesTheOneThatWasUnloaded()
    {
        using var registry = new WorkspaceRegistry(maxWorkspaces: 1, watch: false) { Spare = 1, HasRoom = static () => true };
        var incoming = Path.Join(Fixtures.RepositoryRoot, "fixtures", "SelectionSolution", "SelectionSolution.slnx");

        await registry.LoadAsync(Fixtures.SolutionPath, TestContext.Current.CancellationToken);
        await registry.LoadAsync(Fixtures.RazorSolutionPath, TestContext.Current.CancellationToken);
        await registry.YieldSpareAsync(incoming, TestContext.Current.CancellationToken);

        var loaded = await registry.LoadAsync(incoming, TestContext.Current.CancellationToken);

        Assert.StartsWith("unloaded " + Path.GetFullPath(Fixtures.SolutionPath) + ", the least recently used - at most 1 ", loaded.Displaced, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(32, 24, true)]
    [InlineData(32, 25, false)]
    [InlineData(32, 0, true)]
    public void IsRoomy_WhileAQuarterOfTheMemoryIsFree(long total, long load, bool expected) =>
        Assert.Equal(expected, WorkspaceRegistry.IsRoomy(total, load));

    [Fact]
    public void Remember_PastSixteenEvictions_ForgetsTheOldestAndKeepsTheNewest()
    {
        var memory = new EvictionMemory();
        var start = new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);

        for (var index = 0; index < 17; index++)
            memory.Remember(Name(index), "By.slnx", 4, start.AddSeconds(index));

        Assert.Null(memory.Recalled(Name(0)));
        Assert.Equal(start.AddSeconds(1), memory.Recalled(Name(1))?.EvictedUtc);
        Assert.Equal(start.AddSeconds(16), memory.Recalled(Name(16))?.EvictedUtc);
    }

    [Fact]
    public void Describe_AnEvictionNinetySecondsOld_NamesTheAgeTheEvictingLoadAndTheLimit()
    {
        var eviction = new WorkspaceEviction(new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.Zero), "C:\\repo\\Other.slnx", 4);

        Assert.Equal(
            "evicted 1.5m ago by the load of C:\\repo\\Other.slnx - at most 4 workspace(s) stay loaded (--max-workspaces or TERSE_MAX_WORKSPACES raises it), so this load paid in full again",
            eviction.Describe(new DateTimeOffset(2026, 11, 20, 10, 1, 30, TimeSpan.Zero)));
    }

    private static string Name(int index) => "C:\\repo\\S" + (char)('a' + index) + ".slnx";
}
