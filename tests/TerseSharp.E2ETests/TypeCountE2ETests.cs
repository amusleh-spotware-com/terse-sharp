namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class TypeCountE2ETests
{
    private const string Desk = "src/Fixture.Trading/Desk.cs";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Gate_ForATypeHeaderChangedAlone_CountsItsUnchangedCountsPreExistingAndReportsAGrownOne()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token, CommittedAsync);
        Dictionary<string, object?> arguments = new() { ["path"] = Desk, ["baseRef"] = "HEAD", ["dryRun"] = true };

        await WriteAsync(solution.Root, "sealed partial", string.Empty);
        var header = await solution.CallAsync("gate", arguments);
        await WriteAsync(solution.Root, "sealed partial", "\n    public string Later() => \"later\";\n");
        var grown = await solution.CallAsync("gate", arguments);

        Assert.StartsWith("clean", header, StringComparison.Ordinal);
        Assert.Contains("remaining=0  preExisting=", header, StringComparison.Ordinal);
        Assert.StartsWith("FAILED", grown, StringComparison.Ordinal);
        Assert.Contains("TERSE102 info Policy src/Fixture.Trading/Desk.cs:3:1: Desk - 5 methods exceeds 3", grown.Replace('\\', '/'), StringComparison.Ordinal);
        Assert.DoesNotContain("TERSE115", grown, StringComparison.Ordinal);
    }

    private static async Task CommittedAsync(string root)
    {
        await File.WriteAllTextAsync(Path.Combine(root, ".terse.json"), "{\"policy\":{\"enabled\":true,\"rules\":{\"typeMethods\":3}}}\n", Token);
        await WriteAsync(root, "sealed", string.Empty);
        await FieldReportE2ETests.CommittedAsync(root);
    }

    private static Task WriteAsync(string root, string modifiers, string added) => File.WriteAllTextAsync(
        Path.Combine(root, Desk),
        $$"""
        namespace Fixture.Trading;

        public {{modifiers}} class Desk
        {
            public string Open() => "dryRun";

            public string Close() => "dryRun";

            public string Audit() => "dryRun";

            public string Reset() => "other";
        {{added}}}

        """.ReplaceLineEndings("\n"),
        Token);
}
