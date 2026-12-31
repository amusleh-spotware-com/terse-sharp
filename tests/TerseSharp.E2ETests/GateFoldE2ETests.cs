namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class GateFoldE2ETests
{
    private const string Desk = "src/Fixture.Trading/Desk.cs";
    private const string Fix = "take the content as a parameter and let the caller read or write the file";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Gate_ForFindingsWithOneFix_PrintsTheFixOnceAndEveryPlace_AndVerboseEachInFull()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token, SeededAsync);

        var folded = await solution.CallAsync("gate", Arguments(verbose: false));
        var full = await solution.CallAsync("gate", Arguments(verbose: true));

        Assert.StartsWith("FAILED", folded, StringComparison.Ordinal);
        Assert.Contains("TERSE154 info Policy x3; " + Fix, folded, StringComparison.Ordinal);
        Assert.Equal(1, Count(folded, Fix));
        Assert.Equal(3, Count(folded.Replace('\\', '/'), "\n  " + Desk + ":"));
        Assert.Equal(3, Count(folded, "uses File.Exists, which touches files"));
        Assert.Equal(3, Count(full, Fix));
    }

    private static Dictionary<string, object?> Arguments(bool verbose) => new() { ["path"] = Desk, ["baseRef"] = string.Empty, ["dryRun"] = true, ["verbose"] = verbose };

    private static int Count(string text, string part) => text.Split(part).Length - 1;

    private static async Task SeededAsync(string root)
    {
        await File.WriteAllTextAsync(Path.Combine(root, ".terse.json"), "{\"policy\":{\"enabled\":true,\"rules\":{\"functionalCore\":{\"action\":\"warn\"}}}}\n", Token);
        await File.WriteAllTextAsync(
            Path.Combine(root, Desk),
            "using System.IO;\n\nnamespace Fixture.Trading;\n\npublic static class Desk\n{\n    public static bool Open() => File.Exists(\"open\");\n\n    public static bool Close() => File.Exists(\"close\");\n\n    public static bool Audit() => File.Exists(\"audit\");\n}\n",
            Token);
        await FieldReportE2ETests.CommittedAsync(root);
    }
}
