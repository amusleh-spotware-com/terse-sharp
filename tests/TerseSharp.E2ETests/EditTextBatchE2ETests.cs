namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class EditTextBatchE2ETests(TerseServerFixture server)
{
    private const string Alpha = "src/Fixture.Trading/TwinAlpha.cs";
    private const string Bravo = "src/Fixture.Trading/TwinBravo.cs";
    private const string Beta = "src/Fixture.Trading/Beta/DuplicatedName.cs";
    private const string Fresh = "src/Fixture.Trading/Fresh/CreatedProbe.cs";
    private const string Count = "public int Count() => 1;";
    private const string FreshText = "namespace Fixture.Trading;\n\npublic static class CreatedProbe\n{\n    public static int Value() => 7;\n}\n";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EditText_ABatchCreatingAFileAndEditingAnotherToUseIt_LandsBothUnderOneCompileGate()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);
        var project = await File.ReadAllBytesAsync(solution.ProjectPath, Token);
        var original = await File.ReadAllTextAsync(Full(solution, Alpha), Token);

        var landed = await solution.CallAsync("edit_text", Batch(Entry(Alpha, Count, "public int Count() => CreatedProbe.Value();"), Created(Fresh, FreshText)));
        var read = await solution.CallAsync("get_symbol_source", new() { ["symbolId"] = "CreatedProbe.Value" });
        var edited = await File.ReadAllTextAsync(Full(solution, Alpha), Token);
        await solution.CallAsync("undo_last_change", []);

        Assert.DoesNotContain("ERROR", landed, StringComparison.Ordinal);
        Assert.DoesNotContain("REFUSED", landed, StringComparison.Ordinal);
        Assert.DoesNotContain("UNRESOLVED", landed, StringComparison.Ordinal);
        Assert.Contains("CreatedProbe.cs", landed, StringComparison.Ordinal);
        Assert.Contains("=> 7;", read, StringComparison.Ordinal);
        Assert.Contains("CreatedProbe.Value();", edited, StringComparison.Ordinal);
        Assert.Equal(project, await File.ReadAllBytesAsync(solution.ProjectPath, Token));
        Assert.Equal(original, await File.ReadAllTextAsync(Full(solution, Alpha), Token));
        Assert.False(File.Exists(Full(solution, Fresh)));
    }

    [Fact]
    public async Task EditText_ADryRunOfABatchCreatingAFile_WritesNothingAndItsTokenLandsBoth()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);
        var batch = Batch(Entry(Alpha, Count, "public int Count() => CreatedProbe.Value();"), Created(Fresh, FreshText));
        batch["dryRun"] = true;

        var preview = await solution.CallAsync("edit_text", batch);
        var absent = !File.Exists(Full(solution, Fresh));
        var applied = await solution.CallAsync("edit_text", new() { ["retryWith"] = PreviewToken(preview) });

        Assert.True(absent);
        Assert.Contains("errors=0 (+0)", preview, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
        Assert.True(File.Exists(Full(solution, Fresh)));
    }

    [Fact]
    public async Task EditText_ABatchCreatingAFileThatIsRolledBack_LeavesNoNewFileAndEveryOldByte()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);
        var original = await File.ReadAllBytesAsync(Full(solution, Alpha), Token);

        var rejected = await solution.CallAsync("edit_text", Batch(Entry(Alpha, Count, "public int Count() => CreatedProbe.Missing();"), Created(Fresh, FreshText)));

        Assert.StartsWith("ERROR CompileRegression", rejected, StringComparison.Ordinal);
        Assert.False(Path.Exists(Path.GetDirectoryName(Full(solution, Fresh))));
        Assert.Equal(original, await File.ReadAllBytesAsync(Full(solution, Alpha), Token));
    }

    [Fact]
    public async Task EditText_AnEntryCreatingAFileThatIsNotSource_WritesIt()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);

        var text = await solution.CallAsync("edit_text", Batch(Created("notes/created.md", "# Notes\n")));

        Assert.Contains("created.md", text, StringComparison.Ordinal);
        Assert.Contains("edits=1/1", text, StringComparison.Ordinal);
        Assert.Equal("# Notes", (await File.ReadAllTextAsync(Full(solution, "notes/created.md"), Token)).TrimEnd());
    }

    [Fact]
    public async Task EditText_AnEntryThatMayNotCreateItsFile_IsRefusedAndWritesNothing()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);
        var original = await File.ReadAllBytesAsync(Full(solution, Alpha), Token);
        var escape = "../terse-escape-" + Guid.NewGuid().ToString("N") + ".md";

        var anchored = await solution.CallAsync("edit_text", Batch(Entry(Fresh, "anything", FreshText)));
        var escaped = await solution.CallAsync("edit_text", Batch(Created(escape, "# Notes\n")));
        var existing = await solution.CallAsync("edit_text", Batch(Created(Alpha, FreshText)));

        Assert.Contains("DocumentNotFound", anchored, StringComparison.Ordinal);
        Assert.False(File.Exists(Full(solution, Fresh)));
        Assert.Contains("OutOfWorkspace", escaped, StringComparison.Ordinal);
        Assert.False(File.Exists(Full(solution, escape)));
        Assert.Contains("oldText", existing, StringComparison.Ordinal);
        Assert.Equal(original, await File.ReadAllBytesAsync(Full(solution, Alpha), Token));
    }

    [Fact]
    public async Task EditText_ABatchCreatingAFileWithUsings_LandsEachUsingOnlyInTheFileThatNeedsIt()
    {
        var batch = Batch(Entry(Alpha, Count, "public int Count() => new StringBuilder(\"a\").Length + CreatedProbe.Value();"), Created(Fresh, FreshText));
        batch["usings"] = new[] { "System.Text" };
        batch["dryRun"] = true;

        var text = await server.CallAsync("edit_text", batch);

        Assert.Contains("errors=0 (+0)", text, StringComparison.Ordinal);
        Assert.Equal(1, text.Split("+using System.Text;").Length - 1);
    }

    [Fact]
    public async Task EditText_ARolledBackBatch_NamesTheEntriesThatDidNotApplyAboveItsToken()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);
        var original = await File.ReadAllBytesAsync(Full(solution, Alpha), Token);

        var rejected = await solution.CallAsync("edit_text", Batch(
            Entry(Alpha, Count, "public int Count() => MissingHelper();"),
            Entry(Alpha, "no-such-anchor-anywhere", "x"),
            Entry("src/Fixture.Trading/NoSuchFile.cs", "anything", "x")));
        var lines = rejected.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var tally = Array.FindIndex(lines, static line => line.EndsWith("TwinAlpha.cs  1 of 2 edit(s) did not apply", StringComparison.Ordinal));

        Assert.StartsWith("ERROR CompileRegression", rejected, StringComparison.Ordinal);
        Assert.InRange(tally, 1, lines.Length - 2);
        Assert.StartsWith("FAILED edit 2  InvalidArgument: oldText matched 0 times", lines[tally + 1], StringComparison.Ordinal);
        Assert.Contains("\nREFUSED src/Fixture.Trading/NoSuchFile.cs: DocumentNotFound", rejected, StringComparison.Ordinal);
        Assert.Matches(@"^retryWith=r\d+$", lines[^1]);
        Assert.Equal(original, await File.ReadAllBytesAsync(Full(solution, Alpha), Token));
    }

    [Theory]
    [InlineData(Alpha, "FAILED edit 1")]
    [InlineData("no-such-file.md", "DocumentNotFound")]
    public async Task EditText_ADryRunInWhichNothingLands_HoldsNoToken(string path, string verdict)
    {
        var batch = Batch(Entry(path, "no-such-anchor-anywhere", "x"));
        batch["dryRun"] = true;

        var preview = await server.CallAsync("edit_text", batch);

        Assert.Contains(verdict, preview, StringComparison.Ordinal);
        Assert.DoesNotContain("retryWith=", preview, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_ADryRunLandingInThreeSourceFiles_HoldsAPreviewToken()
    {
        var batch = Batch(
            Entry(Alpha, Count, "public int Count() => 3;"),
            Entry(Bravo, Count, "public int Count() => 4;"),
            Entry(Beta, "public sealed class DuplicatedName;", "public sealed class DuplicatedName;\n\npublic sealed class PreviewedBeta;"));
        batch["dryRun"] = true;

        var preview = await server.CallAsync("edit_text", batch);

        Assert.Contains("3 files changed", preview, StringComparison.Ordinal);
        Assert.Matches(@"^r\d+$", PreviewToken(preview));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EditText_ARenameWhoseOtherMatchAnotherEntryRewrites_LandsInEitherOrder(bool callFirst)
    {
        const string Probe = "RenameAndCallProbe.txt";

        var rename = Entry(Probe, "Old(", "New(");
        var call = Entry(Probe, "run Old(1, 2)", "run New(3)");

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "run Old(1, 2)\ndeclare Old(x)\n" });
        try
        {
            var text = await server.CallAsync("edit_text", callFirst ? Batch(call, rename) : Batch(rename, call));
            var after = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Contains("edits=2/2", text, StringComparison.Ordinal);
            Assert.Contains("run New(3)", after, StringComparison.Ordinal);
            Assert.Contains("declare New(x)", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_AnAnchorStillAmbiguousOnceTheOtherEntriesLanded_IsRefusedWithTheSitesThatAreLeft()
    {
        const string Probe = "StillAmbiguousProbe.txt";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "run Old(1, 2)\ndeclare Old(x)\nagain Old(y)\n" });
        try
        {
            var text = await server.CallAsync("edit_text", Batch(Entry(Probe, "Old(", "New("), Entry(Probe, "run Old(1, 2)", "run New(3)")));

            Assert.Contains("edits=1/2", text, StringComparison.Ordinal);
            Assert.Contains("oldText matched 2 times", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_AnAnchorThatDiffersOnlyByATrailingSpace_NamesThatLineInsteadOfAnIndentation()
    {
        const string Probe = "TrailingSpaceProbe.md";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "one two three \nfour five\nsix\n" });
        try
        {
            var text = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "two three\nfour five\nsix", ["newText"] = "x" });

            Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
            Assert.Contains("line 1 of the file ends in 1 trailing whitespace character(s), line 1 of the anchor in 0", text, StringComparison.Ordinal);
            Assert.DoesNotContain("re-indentation", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Theory]
    [InlineData("Missing()", "7")]
    [InlineData(null, FreshText)]
    public async Task EditText_ACorrectionOfAHeldFileTheBatchCreates_CreatesItWithTheOtherEntries(string? oldText, string newText)
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);
        var broken = FreshText.Replace("=> 7;", "=> Missing();", StringComparison.Ordinal);

        var rejected = await solution.CallAsync("edit_text", Batch(Entry(Alpha, Count, "public int Count() => CreatedProbe.Value();"), Created(Fresh, broken)));
        var retry = Batch(new Dictionary<string, object?> { ["path"] = Fresh, ["oldText"] = oldText, ["newText"] = newText });
        retry["retryWith"] = rejected[(rejected.LastIndexOf('=') + 1)..].Trim();
        var applied = await solution.CallAsync("edit_text", retry);

        Assert.StartsWith("ERROR CompileRegression", rejected, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
        Assert.DoesNotContain("REFUSED", applied, StringComparison.Ordinal);
        Assert.Equal(FreshText.TrimEnd(), (await File.ReadAllTextAsync(Full(solution, Fresh), Token)).ReplaceLineEndings("\n").TrimEnd());
        Assert.Contains("CreatedProbe.Value();", await File.ReadAllTextAsync(Full(solution, Alpha), Token), StringComparison.Ordinal);
    }

    private static string Full(TerseTempSolution solution, string path) => Path.GetFullPath(path, solution.Root);

    private static Dictionary<string, object?> Batch(params object[] entries) => new() { ["edits"] = entries };

    private static Dictionary<string, object?> Entry(string path, string oldText, string newText) =>
        new() { ["path"] = path, ["oldText"] = oldText, ["newText"] = newText };

    private static Dictionary<string, object?> Created(string path, string text) => new() { ["path"] = path, ["newText"] = text };

    private static string PreviewToken(string preview)
    {
        var last = preview.Split('\n', StringSplitOptions.RemoveEmptyEntries)[^1].TrimEnd('\r');

        Assert.StartsWith("retryWith=r", last, StringComparison.Ordinal);
        Assert.EndsWith(" applies this preview", last, StringComparison.Ordinal);

        return last["retryWith=".Length..last.IndexOf(' ', StringComparison.Ordinal)];
    }
}
