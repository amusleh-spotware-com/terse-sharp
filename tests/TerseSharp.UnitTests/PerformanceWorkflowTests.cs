namespace TerseSharp.UnitTests;

public sealed class PerformanceWorkflowTests
{
    [Fact]
    public async Task Ci_MeasuresEveryCommitAgainstTheLastReleaseAndFailsOnARegression()
    {
        var workflow = await File.ReadAllTextAsync(Path.Combine(Fixtures.RepositoryRoot, ".github", "workflows", "ci.yml"), TestContext.Current.CancellationToken);

        Assert.Contains("git describe --tags --abbrev=0 --match 'v*'", workflow, StringComparison.Ordinal);
        Assert.Contains("python3 benchmarks/test_bench.py", workflow, StringComparison.Ordinal);
        Assert.Contains("--scenario benchmarks/budgets.json", workflow, StringComparison.Ordinal);
        Assert.Matches(@"bench\.py --compare .*before\.json.* .*now\.json.* --limit", workflow);
        Assert.DoesNotContain("continue-on-error", workflow, StringComparison.Ordinal);
    }
}
