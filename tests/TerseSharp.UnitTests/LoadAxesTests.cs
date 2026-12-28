using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class LoadAxesTests
{
    [Fact]
    public void Over_KeepsThePreviousValueOfWhatIsNotGiven()
    {
        var previous = new LoadAxes("net11.0", "Release");

        Assert.Equal(previous, new LoadAxes(null, string.Empty).Over(previous));
        Assert.Equal(new LoadAxes("net11.0", "Debug"), new LoadAxes(null, "Debug").Over(previous));
    }

    [Fact]
    public void Same_TreatsAnEmptyValueAsNotGivenAndIgnoresCase()
    {
        Assert.True(new LoadAxes(null, "release").Same(new LoadAxes(string.Empty, "Release")));
        Assert.False(new LoadAxes(null, "Release").Same(default));
    }

    [Fact]
    public async Task LoadAsync_AfterTheServersOwnUnloadForALockedBuild_KeepsTheConfigurationAndAnExplicitLoadDoesNot()
    {
        using var files = TemporarySolution.Create();
        using var registry = new WorkspaceRegistry(watch: false);

        await registry.LoadAsync(files.SolutionPath, new LoadAxes(null, "Release"), TestContext.Current.CancellationToken);
        registry.Unload(files.SolutionPath, reclaim: false);

        var resumed = await registry.LoadAsync(files.SolutionPath, TestContext.Current.CancellationToken);
        var again = await registry.LoadAsync(files.SolutionPath, TestContext.Current.CancellationToken);
        var plain = await registry.LoadAsync(files.SolutionPath, default(LoadAxes), TestContext.Current.CancellationToken);

        Assert.Equal("Release", resumed.Configuration);
        Assert.Same(resumed, again);
        Assert.Null(plain.Configuration);
    }
}
