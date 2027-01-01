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

    [Fact]
    public async Task Analyze_SinceLast_ForFixedFindingsWithOneFix_PrintsTheFixOnce()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token, SeededAsync);
        Dictionary<string, object?> sweep = new() { ["path"] = Desk, ["baseRef"] = string.Empty, ["ids"] = "TERSE154", ["sinceLast"] = true };

        await solution.CallAsync("analyze", sweep);
        await solution.CallAsync("write_text", new() { ["path"] = Desk, ["content"] = "namespace Fixture.Trading;\n\npublic static class Desk;\n", ["overwrite"] = true });

        var repaired = await solution.CallAsync("analyze", sweep);

        Assert.Contains("\nFIXED TERSE154 info Policy x3; " + Fix, repaired, StringComparison.Ordinal);
        Assert.Equal(1, Count(repaired, Fix));
        Assert.Equal(3, Count(repaired.Replace('\\', '/'), "\nFIXED   " + Desk + ":"));
    }

    [Fact]
    public async Task Analyze_ForFindingsWithOneFix_PrintsTheFixOnce_AndCountsFindingsNotLines()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token, SeededAsync);

        var appeared = await solution.CallAsync("analyze", Analyzed(sinceLast: true, maxResults: 0));
        var unchanged = await solution.CallAsync("analyze", Analyzed(sinceLast: true, maxResults: 0));
        var all = await solution.CallAsync("analyze", Analyzed(sinceLast: false, maxResults: 0));
        var capped = await solution.CallAsync("analyze", Analyzed(sinceLast: false, maxResults: 2));

        Assert.Equal(new FoldedAnswer("3 new", 1, 1, 3), Folded(appeared, "x3"));
        Assert.DoesNotContain(Fix, unchanged, StringComparison.Ordinal);
        Assert.Equal(new FoldedAnswer("3", 1, 1, 3), Folded(all, "x3"));
        Assert.Equal(new FoldedAnswer("2/3", 1, 1, 2), Folded(capped, "x2"));
    }

    private static FoldedAnswer Folded(string answer, string times) => new(
        answer[..answer.IndexOf(" diagnostics", StringComparison.Ordinal)],
        Count(answer, "\nTERSE154 info Policy " + times + "; " + Fix),
        Count(answer, Fix),
        Count(answer.Replace('\\', '/'), "\n  " + Desk + ":"));

    private sealed record FoldedAnswer(string Found, int Heads, int Fixes, int Places);

    private static Dictionary<string, object?> Analyzed(bool sinceLast, int maxResults) => new() { ["path"] = Desk, ["baseRef"] = string.Empty, ["ids"] = "TERSE154", ["sinceLast"] = sinceLast, ["maxResults"] = maxResults };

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
