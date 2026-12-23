namespace TerseSharp.E2ETests;

public sealed class SearchAbsenceE2ETests : IAsyncLifetime
{
    private TerseTempSolution solution = null!;

    public async ValueTask InitializeAsync() =>
        solution = await TerseTempSolution.StartAsync(watch: true, TestContext.Current.CancellationToken, WithSessionStateAsync);

    public async ValueTask DisposeAsync() => await solution.DisposeAsync();

    [Theory]
    [InlineData("search_text")]
    [InlineData("search_regex")]
    public async Task ASearchWhoseGlobOnlyMatchesSkippedFiles_SaysExcludedAndNamesTheCallThatReadsThem(string tool)
    {
        var text = await solution.CallAsync(tool, new() { ["query"] = "terse guard", ["glob"] = ".claude/settings*.json" });

        Assert.Contains("0 matches", text, StringComparison.Ordinal);
        Assert.Contains("EXCLUDED  '.claude/settings*.json' matches .claude/settings.json on disk", text, StringComparison.Ordinal);
        Assert.Contains("root=\"" + solution.Root.Replace('\\', '/') + "/.claude\" glob=\"settings*.json\"", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("artifacts/**/*.log", "EXCLUDED  'artifacts/**/*.log' points into artifacts, but the search skips 'artifacts'")]
    [InlineData("src/**/bin/*.log", "EXCLUDED  'src/**/bin/*.log' names 'bin' folders, which every workspace search skips")]
    public async Task ASearchIntoAnExcludedFolderWithNestedFiles_SaysExcluded(string glob, string note)
    {
        var text = await solution.CallAsync("search_text", new() { ["query"] = "terse guard", ["glob"] = glob });

        Assert.Contains("0 matches", text, StringComparison.Ordinal);
        Assert.Contains(note, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AScopeBesideAnAbsoluteGlobOutsideTheWorkspace_IsRefusedInsteadOfIgnored()
    {
        var text = await solution.CallAsync("search_text", new() { ["query"] = "x", ["scope"] = "src", ["glob"] = TerseServerFixture.FixtureRoot });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("drop scope=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheCallAnExcludedSearchNames_FindsTheText()
    {
        var text = await solution.CallAsync("search_text", new() { ["query"] = "terse guard", ["root"] = Path.Combine(solution.Root, ".claude"), ["glob"] = "settings*.json" });

        Assert.StartsWith("1 matches", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("src/**/*.cs")]
    [InlineData("docs/none*.md")]
    public async Task AZeroSearchThatSkippedNothing_SaysNothingAboutExclusion(string glob)
    {
        var text = await solution.CallAsync("search_text", new() { ["query"] = "no-such-literal-7c1e", ["glob"] = glob });

        Assert.Contains("0 matches", text, StringComparison.Ordinal);
        Assert.DoesNotContain("EXCLUDED", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("search_text")]
    [InlineData("search_regex")]
    public async Task AScopeThatIsNoHalfOfTheSolutionOrRidesBesideRoot_IsRefusedNamingWhatToPass(string tool)
    {
        var unknown = await solution.CallAsync(tool, new() { ["query"] = "Order", ["scope"] = "production" });
        var beside = await solution.CallAsync(tool, new() { ["query"] = "Order", ["scope"] = "src", ["root"] = solution.Root });

        Assert.Contains("scope='production'", unknown, StringComparison.Ordinal);
        Assert.Contains("scope=src, scope=test", unknown, StringComparison.Ordinal);
        Assert.StartsWith("ERROR InvalidArgument", beside, StringComparison.Ordinal);
        Assert.Contains("drop scope=", beside, StringComparison.Ordinal);
    }

    private static async Task WithSessionStateAsync(string root)
    {
        Directory.CreateDirectory(Path.Combine(root, ".claude"));
        Directory.CreateDirectory(Path.Combine(root, "artifacts", "logs"));
        await File.WriteAllTextAsync(Path.Combine(root, "artifacts", "logs", "run.log"), "terse guard\n");
        await File.WriteAllTextAsync(Path.Combine(root, ".claude", "settings.json"), "{\"command\":\"terse guard\"}\n");
    }
}
