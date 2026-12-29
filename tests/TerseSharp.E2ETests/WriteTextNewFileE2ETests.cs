namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class WriteTextNewFileE2ETests(TerseServerFixture server)
{
    private const string First = "src/Fixture.Trading/NewPreviewProbe.cs";
    private const string Second = "src/Fixture.Trading/NewPreviewProbeTwo.cs";
    private const string Third = "src/Fixture.Trading/NewPreviewProbeThree.cs";
    private const string Notes = "new-preview-probe.md";
    private const string Import = "using System.Text;";

    [Fact]
    public async Task WriteText_DryRunOfNewFiles_AnswersOneLinePerFileAndTheTextOnlyWithVerbose()
    {
        var files = new[] { Entry(First, Type("NewPreviewProbe", "public int Value => 1;")), Entry(Notes, "alpha\nbravo\n") };

        var dry = await server.CallAsync("write_text", new() { ["files"] = files, ["dryRun"] = true });
        var verbose = await server.CallAsync("write_text", new() { ["files"] = files, ["dryRun"] = true, ["verbose"] = true });

        Assert.Contains(First.Replace('/', Path.DirectorySeparatorChar) + "  new file  lines=6", dry, StringComparison.Ordinal);
        Assert.Contains(Notes + "  new file  lines=2  dryRun - verbose=true shows a new file's text", dry, StringComparison.Ordinal);
        Assert.Contains("errors=0 (+0)", dry, StringComparison.Ordinal);
        Assert.Contains(" applies this preview", dry, StringComparison.Ordinal);
        Assert.DoesNotContain("public int Value", dry, StringComparison.Ordinal);
        Assert.DoesNotContain("bravo", dry, StringComparison.Ordinal);
        Assert.Contains("+    public int Value => 1;", verbose, StringComparison.Ordinal);
        Assert.Contains("+bravo", verbose, StringComparison.Ordinal);
        Assert.False(File.Exists(FullPath(First)));
        Assert.False(File.Exists(FullPath(Notes)));
    }

    [Fact]
    public async Task WriteText_DryRunOfSixNewFiles_CostsUnderATenthOfTheVerboseDiff()
    {
        var body = string.Concat(Enumerable.Repeat("a line of prose the caller already holds in full\n", 90));
        var files = Enumerable.Range(1, 6).Select(index => Entry(string.Create(CultureInfo.InvariantCulture, $"new-preview-{index}.md"), body)).ToArray();

        var dry = await server.CallAsync("write_text", new() { ["files"] = files, ["dryRun"] = true });
        var verbose = await server.CallAsync("write_text", new() { ["files"] = files, ["dryRun"] = true, ["verbose"] = true });

        Assert.Equal(6, dry.Split("  new file  lines=90").Length - 1);
        Assert.InRange(dry.Length, 1, 700);
        Assert.True(dry.Length * 10 < verbose.Length, dry);
    }

    [Fact]
    public async Task WriteText_DryRunOfANewFileThatWouldBeRolledBack_NamesTheErrorAndNotTheText()
    {
        var dry = await server.CallAsync("write_text", new() { ["path"] = First, ["content"] = Type("NewPreviewProbe", "public int Value => MissingPreviewHelper();"), ["dryRun"] = true });

        Assert.Contains("would be rolled back", dry, StringComparison.Ordinal);
        Assert.Contains("The name 'MissingPreviewHelper' does not exist", dry, StringComparison.Ordinal);
        Assert.Contains("  new file  lines=6", dry, StringComparison.Ordinal);
        Assert.DoesNotContain("public int Value", dry, StringComparison.Ordinal);
        Assert.DoesNotContain(" applies this preview", dry, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_DryRunOverAnExistingFile_KeepsTheDiff()
    {
        var dry = await server.CallAsync("write_text", new() { ["path"] = "notes.md", ["content"] = "# Overwritten probe\n", ["overwrite"] = true, ["dryRun"] = true });

        Assert.Contains("+# Overwritten probe", dry, StringComparison.Ordinal);
        Assert.Contains("@@", dry, StringComparison.Ordinal);
        Assert.DoesNotContain("new file", dry, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_DryRunRestoringADeletedFileFromARef_KeepsTheTextTheCallerNeverSent()
    {
        var full = FullPath("notes.md");
        var bytes = await File.ReadAllBytesAsync(full, TestContext.Current.CancellationToken);
        var stamp = File.GetLastWriteTimeUtc(full);

        try
        {
            await server.CallAsync("write_text", new() { ["path"] = "notes.md", ["delete"] = true });

            var dry = await server.CallAsync("write_text", new() { ["path"] = "notes.md", ["ref"] = "HEAD", ["dryRun"] = true });

            Assert.False(File.Exists(full));
            Assert.Contains("@@", dry, StringComparison.Ordinal);
            Assert.DoesNotContain("  new file  ", dry, StringComparison.Ordinal);
        }
        finally
        {
            await FixtureFile.RestoreAsync(full, bytes, stamp);
        }
    }

    [Fact]
    public async Task WriteText_RetryingABatchWithUsings_AddsTheImportOnlyToTheFileThatUsesItAndKeepsTheCallersOwn()
    {
        try
        {
            var rejected = await server.CallAsync("write_text", new()
            {
                ["files"] = new[]
                {
                    Entry(First, Type("NewPreviewProbe", "public int Value => Encoding.UTF8.GetByteCount(\"one\");")),
                    Entry(Second, Type("NewPreviewProbeTwo", "public int Value => 2;")),
                    Entry(Third, Import + "\n\n" + Type("NewPreviewProbeThree", "public int Value => 3;")),
                },
            });

            Assert.Contains("in a files= batch only to the .cs files that use it", rejected, StringComparison.Ordinal);

            var landed = await server.CallAsync("write_text", new() { ["retryWith"] = Token(rejected), ["usings"] = new[] { "System.Text" } });

            Assert.DoesNotContain("ERROR", landed, StringComparison.Ordinal);
            Assert.StartsWith(Import, await ReadAsync(First), StringComparison.Ordinal);
            Assert.StartsWith("namespace Fixture.Trading;", await ReadAsync(Second), StringComparison.Ordinal);
            Assert.Equal(1, (await ReadAsync(Third)).Split(Import).Length - 1);
        }
        finally
        {
            foreach (var path in new[] { First, Second, Third })
                await server.CallAsync("write_text", new() { ["path"] = path, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task WriteText_RetryingABatchWithAnImportNoFileUses_LandsItInEveryFileAsEditTextDoes()
    {
        var preview = await server.CallAsync("write_text", new()
        {
            ["files"] = new[] { Entry(First, Type("NewPreviewProbe", "public int Value => 1;")), Entry(Second, Type("NewPreviewProbeTwo", "public int Value => 2;")) },
            ["dryRun"] = true,
        });

        var replayed = await server.CallAsync("write_text", new() { ["retryWith"] = Token(preview), ["usings"] = new[] { "System.Text" }, ["dryRun"] = true, ["verbose"] = true });

        Assert.Equal(2, replayed.Split("+" + Import).Length - 1);
    }

    [Fact]
    public async Task WriteText_ABatchDryRunThatWouldBeRolledBack_HoldsEveryFileSoTheReplayPreviewsAsLanding()
    {
        var preview = await server.CallAsync("write_text", new()
        {
            ["files"] = new[] { Entry(First, Type("NewPreviewProbe", "public int Value => Encoding.UTF8.GetByteCount(\"one\");")), Entry(Second, Type("NewPreviewProbeTwo", "public int Value => 2;")) },
            ["dryRun"] = true,
        });

        Assert.Contains("would be rolled back as issued", preview, StringComparison.Ordinal);
        Assert.Matches(@"^retryWith=r\d+$", preview.Split('\n')[^1].TrimEnd('\r'));

        var replayed = await server.CallAsync("write_text", new() { ["retryWith"] = Token(preview), ["usings"] = new[] { "System.Text" }, ["dryRun"] = true });

        Assert.StartsWith("2 files changed", replayed, StringComparison.Ordinal);
        Assert.Contains("errors=0 (+0)", replayed, StringComparison.Ordinal);
        Assert.EndsWith(" applies this preview", replayed.TrimEnd(), StringComparison.Ordinal);
    }

    private static Dictionary<string, object?> Entry(string path, string content) => new() { ["path"] = path, ["content"] = content };

    private static string Type(string name, string member) =>
        "namespace Fixture.Trading;\n\npublic sealed class " + name + "\n{\n    " + member + "\n}\n";

    private static string FullPath(string relative) => Path.Combine(TerseServerFixture.FixtureRoot, relative);

    private static Task<string> ReadAsync(string relative) => File.ReadAllTextAsync(FullPath(relative), TestContext.Current.CancellationToken);

    private static string Token(string answer)
    {
        var line = answer.Split('\n').Select(text => text.TrimEnd('\r')).Last(text => text.StartsWith("retryWith=", StringComparison.Ordinal));

        return line["retryWith=".Length..].Split(' ')[0];
    }
}
