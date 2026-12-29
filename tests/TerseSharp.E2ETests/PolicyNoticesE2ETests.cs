namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class PolicyNoticesE2ETests
{
    private const string Order = "src/Fixture.Trading/Order.cs";

    private const string Policy = """{"policy":{"action":"off","overides":[],"analyzers":{"ZZ9999":"warn","ZZ1111":"warn"}}}""";

    private const string Unjudged = "NOTE policy  not judged: ZZ1111, ZZ9999 - no analyzer Fixture.Trading references declares them";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Gate_ForPolicyIdsNoAnalyzerDeclares_KeepsTheNoteUnderACleanVerdict(bool dryRun)
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token, PreparedAsync);

        var answer = await solution.CallAsync("gate", new() { ["path"] = Order, ["baseRef"] = "HEAD", ["dryRun"] = dryRun });
        var lines = answer.ReplaceLineEndings("\n").Split('\n');

        Assert.StartsWith("clean  analyzed=1 ", lines[0], StringComparison.Ordinal);
        Assert.Equal(Unjudged, lines.ElementAtOrDefault(1));
    }

    [Fact]
    public async Task AddMember_UnderAPolicyWithAnUnknownKey_NamesTheNearestOnesAndWorkspaceStatusListsThemAll()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token, PreparedAsync);

        var edited = await solution.CallAsync("add_member", new() { ["typeSymbolId"] = "OrderService", ["declaration"] = "public static int Probe() => 1;", ["dryRun"] = true });
        var status = await solution.CallAsync("workspace_status", []);

        Assert.Contains(".terse.json: overides (nearest: overrides", edited, StringComparison.Ordinal);
        Assert.DoesNotContain("rules are ", edited, StringComparison.Ordinal);
        Assert.Contains(Unjudged, edited, StringComparison.Ordinal);
        Assert.Contains(".terse.json: overides - policy keys are enabled, action, allowOverride", status, StringComparison.Ordinal);
        Assert.Contains("rules are ", status, StringComparison.Ordinal);
    }

    private static async Task PreparedAsync(string root)
    {
        await File.WriteAllTextAsync(Path.Combine(root, ".terse.json"), Policy, Token);
        await FieldReportE2ETests.CommittedAsync(root);
    }
}
