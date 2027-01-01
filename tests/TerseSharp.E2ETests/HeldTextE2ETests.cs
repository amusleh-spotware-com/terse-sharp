namespace TerseSharp.E2ETests;

public sealed class HeldTextE2ETests : IAsyncLifetime
{
    private const string Policy = """{ "policy": { "bans": { "apis": { "T:System.IO.File": { "message": "inject a file service", "action": "reject" } } } } }""";

    private const string SeedPath = "src/Selection.Core/HeldSeed.cs";

    private const string SamplePath = "src/Selection.Core/HeldSample.cs";

    private const string OtherPath = "src/Selection.Core/HeldOther.cs";

    private const string Banned = "System.IO.File.Exists(path)";

    private const string Other = "namespace Selection.Core;\n\npublic static class HeldOther;\n";

    private const string Seed = "namespace Selection.Core;\n\npublic static class HeldSeed\n{\n    public static bool Declared(string path) => path.Length > 10;\n\n    public static bool Bodied(string path) => path.Length > 20;\n\n    public static bool Edited(string path) => path.Length > 30;\n}\n";

    private static readonly Probe[] Probes =
    [
        new("replace_symbol", new() { ["symbolId"] = "HeldSeed.Declared", ["declaration"] = $"public static bool Declared(string path) => {Banned};" }, "declaration", "public static bool Declared(string path) => path.Length > 11;", "path.Length > 11"),
        new("replace_symbol_body", new() { ["symbolId"] = "HeldSeed.Bodied", ["body"] = $"=> {Banned}" }, "body", "=> path.Length > 21", "path.Length > 21"),
        new("edit_text", new() { ["path"] = SeedPath, ["oldText"] = "path.Length > 30", ["newText"] = Banned }, "newText", "path.Length > 31", "path.Length > 31"),
        new("add_member", new() { ["typeSymbolId"] = "HeldSeed", ["declaration"] = $"public static bool Added(string path) => {Banned};" }, "declaration", "public static bool Added(string path) => path.Length > 41;", "path.Length > 41"),
        new("write_text", new() { ["path"] = SamplePath, ["content"] = Sample(Banned) }, "content", Sample("path.Length > 51"), "path.Length > 51"),
    ];

    private readonly string root = Path.Combine(TerseServerFixture.RepositoryRoot, "artifacts", "e2e-heldtext-" + Guid.NewGuid().ToString("N"));

    private TerseServerProcess server = null!;

    public async ValueTask InitializeAsync()
    {
        TerseTempSolution.Copy(Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "SelectionSolution"), root);
        await File.WriteAllTextAsync(Path.Combine(root, ".terse.json"), Policy, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(root, SeedPath), Seed, TestContext.Current.CancellationToken);

        server = await TerseServerProcess.StartAsync(
            root,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(root, "SelectionSolution.slnx")],
            new Dictionary<string, string> { ["TERSE_GATE_TIMING_MS"] = "0" },
            TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await server.StopAsync();
        TerseTempSolution.Delete(root);
    }

    [Fact]
    public async Task EveryEditTool_ADryRunThePolicyRefuses_EndsWithATokenThatLandsWithTheCorrectionAlone()
    {
        foreach (var probe in Probes)
        {
            var preview = await CallAsync(probe.Tool, new(probe.Arguments) { ["dryRun"] = true });

            Assert.Contains("WARNING would be rolled back by policy  ", preview, StringComparison.Ordinal);
            Assert.Contains("send the token with only the correction: ", preview, StringComparison.Ordinal);

            var landed = await CallAsync(probe.Tool, new() { ["retryWith"] = Token(preview), [probe.Parameter] = probe.Correction });

            Assert.False(landed.Contains("ERROR", StringComparison.Ordinal), probe.Tool + ": " + landed);
            Assert.Contains(probe.Lands, await ReadAsync(probe.Tool is "write_text" ? SamplePath : SeedPath), StringComparison.Ordinal);
        }

        Assert.DoesNotContain(Banned, await ReadAsync(SeedPath), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_ForTwoMembersOneOfWhichThePolicyRefuses_SaysTheCorrectionReplacesThemAll()
    {
        var rejected = await CallAsync("add_member", new() { ["typeSymbolId"] = "HeldSeed", ["declarations"] = new[] { $"public static bool First(string path) => {Banned};", "public static bool Second(string path) => path.Length > 62;" } });

        Assert.Contains("declaration= with every held member, the corrected one among them, because it replaces them all", rejected, StringComparison.Ordinal);

        var landed = await CallAsync("add_member", new() { ["retryWith"] = Token(rejected), ["declarations"] = new[] { "public static bool First(string path) => path.Length > 61;", "public static bool Second(string path) => path.Length > 62;" } });
        var source = await ReadAsync(SeedPath);

        Assert.False(landed.Contains("ERROR", StringComparison.Ordinal), landed);
        Assert.Contains("path.Length > 61", source, StringComparison.Ordinal);
        Assert.Contains("path.Length > 62", source, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithNewTextAloneBesideAWriteTextToken_AsksForTheTextItReplaces()
    {
        var rejected = await CallAsync("write_text", new() { ["path"] = SamplePath, ["content"] = Sample(Banned) });
        var refused = await CallAsync("edit_text", new() { ["retryWith"] = Token(rejected), ["newText"] = "path.Length > 1" });

        Assert.StartsWith("ERROR InvalidArgument: newText= came without oldText=", refused, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(root, SamplePath)));
    }

    [Fact]
    public async Task EditText_WithATokenOfARejectedWriteText_ChangesOneLineOfTheHeldFileAndLandsIt()
    {
        var rejected = await CallAsync("write_text", new() { ["path"] = SamplePath, ["content"] = Sample(Banned) });

        Assert.StartsWith("ERROR PolicyViolation", rejected, StringComparison.Ordinal);
        Assert.Contains("edit_text takes this token too", rejected, StringComparison.Ordinal);

        var landed = await CallAsync("edit_text", new() { ["retryWith"] = Token(rejected), ["edits"] = new[] { Correction() } });

        Assert.False(landed.Contains("ERROR", StringComparison.Ordinal), landed);
        Assert.Equal(Sample("path.Length > 1"), await ReadAsync(SamplePath));
    }

    [Fact]
    public async Task EditText_WithATokenOfARejectedBatch_NeedsThePathAndThenLandsEveryHeldFile()
    {
        var rejected = await CallAsync("write_text", new()
        {
            ["files"] = new Dictionary<string, object?>[]
            {
                new() { ["path"] = SamplePath, ["content"] = Sample(Banned) },
                new() { ["path"] = OtherPath, ["content"] = Other },
            },
        });
        var unaddressed = await CallAsync("edit_text", new() { ["retryWith"] = Token(rejected), ["edits"] = new[] { Correction() } });

        Assert.StartsWith("ERROR InvalidArgument: edits[0] carries no path and the token holds 2 files", unaddressed, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(root, OtherPath)));

        var addressed = new Dictionary<string, object?>(Correction()) { ["path"] = SamplePath };
        var landed = await CallAsync("edit_text", new() { ["retryWith"] = Token(rejected), ["edits"] = new[] { addressed } });

        Assert.False(landed.Contains("ERROR", StringComparison.Ordinal), landed);
        Assert.Equal(Sample("path.Length > 1"), await ReadAsync(SamplePath));
        Assert.Equal(Other, await ReadAsync(OtherPath));
    }

    [Fact]
    public async Task EditText_WithATokenOfARejectedWriteTextAndAnEditOfAnotherFile_LandsBothAsOneChange()
    {
        var rejected = await CallAsync("write_text", new() { ["path"] = SamplePath, ["content"] = Sample(Banned) });
        var addressed = new Dictionary<string, object?>(Correction()) { ["path"] = SamplePath };
        var landed = await CallAsync("edit_text", new() { ["retryWith"] = Token(rejected), ["edits"] = new[] { addressed, Beside("HeldSample.Held(path)") } });

        Assert.False(landed.Contains("ERROR", StringComparison.Ordinal), landed);
        Assert.Equal(Sample("path.Length > 1"), await ReadAsync(SamplePath));
        Assert.Equal(Seed.Replace("path.Length > 30", "HeldSample.Held(path)", StringComparison.Ordinal), await ReadAsync(SeedPath));
    }

    [Fact]
    public async Task EditText_WithATokenAndAnEditOfAnotherFileThatDoesNotCompile_WritesNothingAndHoldsBoth()
    {
        var rejected = await CallAsync("write_text", new() { ["path"] = SamplePath, ["content"] = Sample(Banned) });
        var addressed = new Dictionary<string, object?>(Correction()) { ["path"] = SamplePath };
        var refused = await CallAsync("edit_text", new() { ["retryWith"] = Token(rejected), ["edits"] = new[] { addressed, Beside("HeldSample.Missing(path)") } });
        var tokens = refused[(refused.LastIndexOf('=') + 1)..];

        Assert.StartsWith("ERROR CompileRegression", refused, StringComparison.Ordinal);
        Assert.Matches(@"\nretryWith=r\d+,r\d+$", refused);
        Assert.False(File.Exists(Path.Combine(root, SamplePath)));
        Assert.Equal(Seed, await ReadAsync(SeedPath));

        var landed = await CallAsync("edit_text", new()
        {
            ["retryWith"] = tokens,
            ["edits"] = new[] { new Dictionary<string, object?> { ["path"] = SeedPath, ["oldText"] = "HeldSample.Missing(path)", ["newText"] = "HeldSample.Held(path)" } },
        });

        Assert.False(landed.Contains("ERROR", StringComparison.Ordinal), landed);
        Assert.Equal(Sample("path.Length > 1"), await ReadAsync(SamplePath));
        Assert.Contains("Edited(string path) => HeldSample.Held(path);", await ReadAsync(SeedPath), StringComparison.Ordinal);
    }

    private static Dictionary<string, object?> Beside(string condition) => new() { ["path"] = SeedPath, ["oldText"] = "path.Length > 30", ["newText"] = condition };

    private static string Sample(string condition) =>
        $"namespace Selection.Core;\n\npublic static class HeldSample\n{{\n    public static bool Held(string path) => {condition};\n}}\n";

    private static Dictionary<string, object?> Correction() => new() { ["oldText"] = Banned, ["newText"] = "path.Length > 1" };

    private static string Token(string answer)
    {
        var last = answer[(answer.LastIndexOf('\n') + 1)..];

        Assert.Matches(@"^retryWith=r\d+$", last);

        return last["retryWith=".Length..];
    }

    private Task<string> CallAsync(string tool, Dictionary<string, object?> arguments) =>
        server.CallAsync(tool, arguments, TestContext.Current.CancellationToken);

    private async Task<string> ReadAsync(string path) =>
        (await File.ReadAllTextAsync(Path.Combine(root, path), TestContext.Current.CancellationToken)).ReplaceLineEndings("\n");

    private sealed record Probe(string Tool, Dictionary<string, object?> Arguments, string Parameter, string Correction, string Lands);
}
