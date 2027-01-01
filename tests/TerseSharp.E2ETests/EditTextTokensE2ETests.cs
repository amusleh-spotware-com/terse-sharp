namespace TerseSharp.E2ETests;

public sealed class EditTextTokensE2ETests
{
    private const string Alpha = "src/Fixture.Trading/TwinAlpha.cs";
    private const string Bravo = "src/Fixture.Trading/TwinBravo.cs";
    private const string Fresh = "src/Fixture.Trading/Fresh/PlannedProbe.cs";
    private const string Count = "public int Count() => 1;";
    private const string FreshText = "namespace Fixture.Trading;\n\npublic static class PlannedProbe\n{\n    public static int Value() => 7;\n}\n";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("edit_text")]
    [InlineData("write_text")]
    public async Task RetryWith_SeveralTokensThatNeedEachOther_LandAsOneChangeThatOneUndoReverts(string tool)
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);
        var original = await ReadAsync(solution, Alpha);
        var caller = await PreviewedAsync(solution, Alpha, "public int Count() => PlannedProbe.Value();");
        var other = await PreviewedAsync(solution, Bravo, "public int Count() => 4;");
        var created = Held(await solution.CallAsync("write_text", new() { ["path"] = Fresh, ["content"] = FreshText, ["dryRun"] = true }));

        var landed = await solution.CallAsync(tool, new() { ["retryWith"] = string.Join(',', caller, other, created) });
        var (alpha, bravo, fresh) = (await ReadAsync(solution, Alpha), await ReadAsync(solution, Bravo), await ReadAsync(solution, Fresh));
        await solution.CallAsync("undo_last_change", []);

        Assert.DoesNotContain("ERROR", landed, StringComparison.Ordinal);
        Assert.DoesNotContain("retryWith=", landed, StringComparison.Ordinal);
        Assert.Contains("PlannedProbe.Value();", alpha, StringComparison.Ordinal);
        Assert.Contains("Count() => 4;", bravo, StringComparison.Ordinal);
        Assert.Equal(FreshText.TrimEnd(), fresh.TrimEnd());
        Assert.Equal(original, await ReadAsync(solution, Alpha));
        Assert.False(File.Exists(Full(solution, Fresh)));
    }

    [Fact]
    public async Task EditText_WithOneTokenThatNoLongerApplies_LandsNoneOfTheOthersAndNamesIt()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);
        var original = await ReadAsync(solution, Alpha);
        var first = await PreviewedAsync(solution, Alpha, "public int Count() => 3;");
        var second = await PreviewedAsync(solution, Bravo, "public int Count() => 4;");
        await solution.CallAsync("edit_text", new() { ["path"] = Bravo, ["oldText"] = Count, ["newText"] = "public int Count() => 9;" });

        var refused = await solution.CallAsync("edit_text", new() { ["retryWith"] = first + "," + second });

        Assert.StartsWith($"ERROR InvalidArgument: nothing was written, because {second} does not apply to '{Bravo}'", refused, StringComparison.Ordinal);
        Assert.Equal(original, await ReadAsync(solution, Alpha));
    }

    [Fact]
    public async Task EditText_WithSeveralTokensThatDoNotCompile_KeepsThemAllBehindOneLineThatTakesACorrection()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);
        var original = await ReadAsync(solution, Bravo);
        var first = await PreviewedAsync(solution, Alpha, "public int Count() => Missing();");
        var second = await PreviewedAsync(solution, Bravo, "public int Count() => 4;");

        var rejected = await solution.CallAsync("edit_text", new() { ["retryWith"] = first + "," + second });
        var untouched = await ReadAsync(solution, Bravo);
        var landed = await solution.CallAsync("edit_text", new()
        {
            ["retryWith"] = first + "," + second,
            ["edits"] = new[] { new Dictionary<string, object?> { ["path"] = Alpha, ["oldText"] = "Missing()", ["newText"] = "5" } },
        });

        Assert.StartsWith("ERROR CompileRegression", rejected, StringComparison.Ordinal);
        Assert.EndsWith($"\nretryWith={first},{second}", rejected, StringComparison.Ordinal);
        Assert.Equal(original, untouched);
        Assert.DoesNotContain("ERROR", landed, StringComparison.Ordinal);
        Assert.Contains("Count() => 5;", await ReadAsync(solution, Alpha), StringComparison.Ordinal);
        Assert.Contains("Count() => 4;", await ReadAsync(solution, Bravo), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RetryWith_AListThatCannotLandTogether_IsRefusedAndWritesNothing()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);
        var original = await ReadAsync(solution, Alpha);
        var first = await PreviewedAsync(solution, Alpha, "public int Count() => 3;");
        var symbol = Held(await solution.CallAsync("replace_symbol_body", new() { ["symbolId"] = "OrderService.Submit", ["body"] = "=> throw new System.InvalidOperationException()", ["dryRun"] = true }));

        var foreign = await solution.CallAsync("edit_text", new() { ["retryWith"] = first + "," + symbol });
        var aimed = await solution.CallAsync("write_text", new() { ["retryWith"] = first + "," + first, ["files"] = new[] { new Dictionary<string, object?> { ["path"] = Fresh, ["content"] = FreshText } } });
        var single = await solution.CallAsync("replace_symbol_body", new() { ["retryWith"] = symbol + "," + first });

        Assert.StartsWith($"ERROR InvalidArgument: retryWith={symbol} was issued by replace_symbol_body, not by edit_text", foreign, StringComparison.Ordinal);
        Assert.StartsWith("ERROR InvalidArgument: several tokens land as they were issued", aimed, StringComparison.Ordinal);
        Assert.StartsWith("ERROR InvalidArgument: replace_symbol_body replays one token per call", single, StringComparison.Ordinal);
        Assert.Equal(original, await ReadAsync(solution, Alpha));
    }

    private static async Task<string> PreviewedAsync(TerseTempSolution solution, string path, string newText) =>
        Held(await solution.CallAsync("edit_text", new() { ["path"] = path, ["oldText"] = Count, ["newText"] = newText, ["dryRun"] = true }));

    private static string Held(string answer)
    {
        var line = answer.Split('\n').Last(static entry => entry.StartsWith("retryWith=r", StringComparison.Ordinal));

        return line["retryWith=".Length..].Replace(" applies this preview", string.Empty, StringComparison.Ordinal).Trim();
    }

    private static string Full(TerseTempSolution solution, string path) => Path.GetFullPath(path, solution.Root);

    private static async Task<string> ReadAsync(TerseTempSolution solution, string path) =>
        (await File.ReadAllTextAsync(Full(solution, path), Token)).ReplaceLineEndings("\n");
}
