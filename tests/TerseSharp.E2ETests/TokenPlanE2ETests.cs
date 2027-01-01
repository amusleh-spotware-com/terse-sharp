namespace TerseSharp.E2ETests;

public sealed class TokenPlanE2ETests
{
    private const string Alpha = "src/Fixture.Trading/TwinAlpha.cs";
    private const string Bravo = "src/Fixture.Trading/TwinBravo.cs";
    private const string Count = "public int Count() => 1;";
    private const string Preview = " applies this preview";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RetryWith_WhenOneFileIsReadOnly_WritesNoneOfThem()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);
        var original = await ReadAsync(solution, Alpha);
        await WriteAsync(solution, "kept.md", "kept\n");
        var code = await PreviewedAsync(solution, Alpha, Count, "public int Count() => 3;");
        var text = await PreviewedAsync(solution, "kept.md", "kept", "lost");
        File.SetAttributes(Full(solution, "kept.md"), FileAttributes.ReadOnly);

        var refused = await solution.CallAsync("edit_text", new() { ["retryWith"] = code + "," + text });
        File.SetAttributes(Full(solution, "kept.md"), FileAttributes.Normal);

        Assert.StartsWith("ERROR ReadOnly", refused, StringComparison.Ordinal);
        Assert.EndsWith($"\nretryWith={code},{text}", refused, StringComparison.Ordinal);
        Assert.Equal(original, await ReadAsync(solution, Alpha));
    }

    [Fact]
    public async Task RetryWith_AnEditOfTheFinalNewline_LandsItAsTheEditSaysAndNotAsAWholeWriteWould()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);
        await WriteAsync(solution, "end.md", "first\nlast\n");
        var ending = await PreviewedAsync(solution, "end.md", "last\n", "last");
        var other = await PreviewedAsync(solution, Bravo, Count, "public int Count() => 4;");

        var landed = await solution.CallAsync("edit_text", new() { ["retryWith"] = ending + "," + other });

        Assert.DoesNotContain("ERROR", landed, StringComparison.Ordinal);
        Assert.Equal("first\nlast", await ReadAsync(solution, "end.md"));
    }

    [Fact]
    public async Task RetryWith_AHeldFileAndAnEditThatRewritesAnother_ProtectsOnlyTheHeldOne()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);
        await WriteAsync(solution, "short.md", "ro\n");
        await WriteAsync(solution, "taken.md", "one\ntwo\nthree\nfour\nfive\n");
        var created = Held(await solution.CallAsync("write_text", new() { ["path"] = "fresh.md", ["content"] = "fresh\n", ["dryRun"] = true }));
        var unrelated = Held(await solution.CallAsync("write_text", new() { ["files"] = new[] { Whole("taken.md", "alpha\nbeta\ngamma\ndelta\n"), Whole("extra.md", "extra\n") } }));

        var landed = await solution.CallAsync("edit_text", new() { ["retryWith"] = created, ["edits"] = new[] { Edit("short.md", "ro", "RO") } });
        var refused = await solution.CallAsync("edit_text", new() { ["retryWith"] = unrelated, ["edits"] = new[] { Edit("short.md", "RO", "ro") } });
        var tokens = Held(refused);
        var replaced = await solution.CallAsync("write_text", new() { ["retryWith"] = tokens, ["overwrite"] = true });

        Assert.DoesNotContain("ERROR", landed, StringComparison.Ordinal);
        Assert.Contains("taken.md already exists", refused, StringComparison.Ordinal);
        Assert.Contains("to write_text with overwrite=true", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", replaced, StringComparison.Ordinal);
        Assert.Equal("ro\n", await ReadAsync(solution, "short.md"));
        Assert.StartsWith("alpha", await ReadAsync(solution, "taken.md"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RetryWith_AListPreviewedWithImportsAndForce_HoldsBothForTheLineItPrints()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);
        await WriteAsync(solution, "scratch/tool.cs", "class Tool;\n");
        var builder = await HeldAsync(solution, new() { ["path"] = Alpha, ["oldText"] = Count, ["newText"] = "public int Count() => new StringBuilder().Length;" });
        var other = await PreviewedAsync(solution, Bravo, Count, "public int Count() => 4;");

        var preview = await solution.CallAsync("edit_text", new()
        {
            ["retryWith"] = builder + "," + other,
            ["edits"] = new[] { Edit("scratch/tool.cs", "Tool", "Kit") },
            ["usings"] = new[] { "System.Text" },
            ["force"] = true,
            ["dryRun"] = true,
        });
        var flags = Held(await solution.CallAsync("edit_text", new() { ["retryWith"] = builder + "," + other, ["usings"] = new[] { "System.Text" }, ["dryRun"] = true }));
        var editless = await solution.CallAsync("edit_text", new() { ["retryWith"] = flags[(flags.LastIndexOf(',') + 1)..] });
        var landed = await solution.CallAsync("edit_text", new() { ["retryWith"] = Held(preview) });

        Assert.EndsWith(Preview, preview, StringComparison.Ordinal);
        Assert.Contains("holds only the usings=, force= or overwrite= sent beside other tokens", editless, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", landed, StringComparison.Ordinal);
        Assert.Contains("using System.Text;", await ReadAsync(solution, Alpha), StringComparison.Ordinal);
        Assert.DoesNotContain("using System.Text;", await ReadAsync(solution, Bravo), StringComparison.Ordinal);
        Assert.Contains("class Kit;", await ReadAsync(solution, "scratch/tool.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RetryWith_ATokenAddedAfterAPreviewWithOverwrite_KeepsItsOwnGuard()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);
        await WriteAsync(solution, "taken.md", "one\ntwo\nthree\nfour\nfive\n");
        var created = Held(await solution.CallAsync("write_text", new() { ["path"] = "fresh.md", ["content"] = "fresh\n", ["dryRun"] = true }));
        var other = await PreviewedAsync(solution, Bravo, Count, "public int Count() => 4;");
        var flagged = Held(await solution.CallAsync("write_text", new() { ["retryWith"] = created + "," + other, ["overwrite"] = true, ["dryRun"] = true }));
        var unrelated = Held(await solution.CallAsync("write_text", new() { ["files"] = new[] { Whole("taken.md", "alpha\nbeta\ngamma\ndelta\n"), Whole("extra.md", "extra\n") } }));

        var refused = await solution.CallAsync("write_text", new() { ["retryWith"] = flagged + "," + unrelated });

        Assert.StartsWith("ERROR InvalidArgument: taken.md already exists", refused, StringComparison.Ordinal);
        Assert.StartsWith("one", await ReadAsync(solution, "taken.md"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RetryWith_ImportsSentBesideAList_AreAddedToThoseTheTokensHold()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);
        var builder = Held(await solution.CallAsync("edit_text", Edit(Alpha, Count, "public int Count() => new StringBuilder().Length;")));
        var holding = await HeldAsync(solution, new(Edit(Bravo, Count, "[MethodImpl(MethodImplOptions.NoInlining)]\n    public int Count() => 1;")) { ["usings"] = new[] { "System.Runtime.CompilerServices" } });

        var refused = await solution.CallAsync("edit_text", new() { ["retryWith"] = builder + "," + holding });
        var landed = await solution.CallAsync("edit_text", new() { ["retryWith"] = Held(refused), ["usings"] = new[] { "System.Text" } });

        Assert.StartsWith("ERROR CompileRegression", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", landed, StringComparison.Ordinal);
        Assert.Contains("using System.Text;", await ReadAsync(solution, Alpha), StringComparison.Ordinal);
        Assert.Contains("using System.Runtime.CompilerServices;", await ReadAsync(solution, Bravo), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RetryWith_ImportsOfOneToken_NeverReachTheFileOfAnother()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);
        await WriteAsync(solution, "scratch/tool.cs", "class Tool;\n");
        var loose = await HeldAsync(solution, new() { ["path"] = "scratch/tool.cs", ["oldText"] = "Tool", ["newText"] = "Kit", ["force"] = true });
        var importing = await HeldAsync(solution, new() { ["path"] = Alpha, ["oldText"] = Count, ["newText"] = "public int Count() => new StringBuilder().Length;", ["usings"] = new[] { "System.Text" } });

        var landed = await solution.CallAsync("edit_text", new() { ["retryWith"] = loose + "," + importing });

        Assert.DoesNotContain("ERROR", landed, StringComparison.Ordinal);
        Assert.Equal("class Kit;\n", await ReadAsync(solution, "scratch/tool.cs"));
        Assert.Contains("using System.Text;", await ReadAsync(solution, Alpha), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RetryWith_AListThatDoesNotFit_EndsWithTheTokensAndSaysWhatIsNotHeld()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);
        var first = await PreviewedAsync(solution, Alpha, Count, "public int Count() => 3;");
        var second = await PreviewedAsync(solution, Bravo, Count, "public int Count() => 4;");

        var stray = await solution.CallAsync("edit_text", new() { ["retryWith"] = first + "," + second, ["edits"] = new[] { Edit(Alpha, "Count() => 8", "Count() => 9") } });
        await solution.CallAsync("edit_text", new() { ["path"] = Bravo, ["oldText"] = Count, ["newText"] = "public int Count() => 9;" });
        var stale = await solution.CallAsync("edit_text", new() { ["retryWith"] = first + "," + second, ["edits"] = new[] { Edit(Alpha, "Count() => 3", "Count() => 5") } });
        var renewed = await PreviewedAsync(solution, Bravo, "Count() => 9", "Count() => 4");
        var landed = await solution.CallAsync("edit_text", new() { ["retryWith"] = Held(stale).Replace(second, renewed, StringComparison.Ordinal) });

        Assert.EndsWith($"edits= is not - send it again, corrected, beside them\nretryWith={first},{second}", stray, StringComparison.Ordinal);
        Assert.StartsWith($"{first},{second},r", Held(stale), StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", landed, StringComparison.Ordinal);
        Assert.Contains("Count() => 5;", await ReadAsync(solution, Alpha), StringComparison.Ordinal);
        Assert.Contains("Count() => 4;", await ReadAsync(solution, Bravo), StringComparison.Ordinal);
    }

    private static Dictionary<string, object?> Edit(string path, string oldText, string newText) => new() { ["path"] = path, ["oldText"] = oldText, ["newText"] = newText };

    private static Dictionary<string, object?> Whole(string path, string content) => new() { ["path"] = path, ["content"] = content };

    private static Task<string> PreviewedAsync(TerseTempSolution solution, string path, string oldText, string newText) =>
        HeldAsync(solution, Edit(path, oldText, newText));

    private static async Task<string> HeldAsync(TerseTempSolution solution, Dictionary<string, object?> edit) =>
        Held(await solution.CallAsync("edit_text", new(edit) { ["dryRun"] = true }));

    private static string Held(string answer) =>
        answer.Split('\n').Last(static line => line.StartsWith("retryWith=r", StringComparison.Ordinal))["retryWith=".Length..].Replace(Preview, string.Empty, StringComparison.Ordinal).Trim();

    private static string Full(TerseTempSolution solution, string path) => Path.GetFullPath(path, solution.Root);

    private static async Task WriteAsync(TerseTempSolution solution, string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Full(solution, path)) ?? solution.Root);
        await File.WriteAllTextAsync(Full(solution, path), text, Token);
    }

    private static async Task<string> ReadAsync(TerseTempSolution solution, string path) =>
        (await File.ReadAllTextAsync(Full(solution, path), Token)).ReplaceLineEndings("\n");
}
