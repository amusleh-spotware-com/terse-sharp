using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(OfferMemoCollection))]
public sealed class WorkspaceRoutingTests
{
    [Fact]
    public async Task RestoredAsync_OfAnEvictedSolution_LoadsItWithTheAxesItHadAndNamesBothEvictions()
    {
        using var registry = new WorkspaceRegistry(maxWorkspaces: 1, watch: false);
        var solution = Path.GetFullPath(Fixtures.SolutionPath);
        var razor = Path.GetFullPath(Fixtures.RazorSolutionPath);

        await registry.LoadAsync(solution, new LoadAxes(null, "Release"), TestContext.Current.CancellationToken);
        await registry.LoadAsync(razor, TestContext.Current.CancellationToken);

        Assert.Equal([solution, solution, solution, null, null], new[] { "FixtureSolution", Path.GetDirectoryName(solution), solution, "NoSuchSolution", " " }.Select(registry.Evicted));

        var note = await registry.RestoredAsync(solution, TestContext.Current.CancellationToken);

        Assert.StartsWith("workspace=FixtureSolution.slnx was loaded again - evicted ", note, StringComparison.Ordinal);
        Assert.Contains("; unloaded " + razor, note, StringComparison.Ordinal);
        Assert.Equal("Release", Assert.Single(registry.All()).Load.Configuration);
        Assert.Null(registry.Evicted("FixtureSolution"));
    }

    [Fact]
    public async Task Owner_ForATokensRoot_NamesItsSolutionOnlyWhereTheHintDoesNotContradictIt()
    {
        using var registry = new WorkspaceRegistry(maxWorkspaces: 1, watch: false);
        var solution = Path.GetFullPath(Fixtures.SolutionPath);
        var razor = Path.GetFullPath(Fixtures.RazorSolutionPath);

        await registry.LoadAsync(razor, TestContext.Current.CancellationToken);
        await registry.LoadAsync(solution, TestContext.Current.CancellationToken);

        Assert.Equal(solution, registry.Owner(null, Path.GetDirectoryName(solution)!));
        Assert.Equal(razor, registry.Owner(" ", Path.GetDirectoryName(razor)!));
        Assert.Equal(AppContext.BaseDirectory, registry.Owner(null, AppContext.BaseDirectory));
        Assert.Null(registry.Owner("FixtureSolution", Path.GetDirectoryName(razor)!));
    }

    [Fact]
    public void Closeness_RanksTheSolutionHoldingTheWorkingDirectoryAboveOneBelowItAndOneElsewhere()
    {
        var working = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!;
        using var registry = new WorkspaceRegistry { WorkingDirectory = working };

        Assert.Equal([2, 2, 1, 0], new[] { Path.GetDirectoryName(working)!, working, AppContext.BaseDirectory, Path.GetTempPath() }.Select(registry.Closeness));
    }

    [Fact]
    public void Changed_WhenRemembered_IsTrueOncePerTopicAndAgainOnlyWhenItsValueMoves()
    {
        OfferMemo.Forget();
        OfferMemo.Remember(true);

        try
        {
            Assert.Equal([true, false, true, true, true], new[] { ("home", "A"), ("home", "A"), ("other", "A"), ("home", "B"), ("home", "A") }.Select(entry => OfferMemo.Changed(entry.Item1, entry.Item2)));
        }
        finally
        {
            OfferMemo.Remember(false);
            OfferMemo.Forget();
        }
    }
}
