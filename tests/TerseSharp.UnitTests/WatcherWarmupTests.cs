using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class WatcherWarmupTests
{
    [Fact]
    public async Task LoadAsync_WithTheWatcherOn_ReturnsOnlyOnceThisProcessHasHandledAFileEvent()
    {
        using var files = TemporarySolution.Create();
        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(files.SolutionPath, TestContext.Current.CancellationToken);

        Assert.True(WatcherWarmup.OnceAsync().IsCompletedSuccessfully);
        Assert.SkipWhen(OperatingSystem.IsMacOS(), "FSEvents may deliver later than the two seconds the warm-up waits");
        Assert.True(await WatcherWarmup.DeliverOneAsync());
    }
}
