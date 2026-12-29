namespace TerseSharp.E2ETests;

public sealed class PolicyConventionsE2ETests : IAsyncLifetime
{
    private const string Violation = "ERROR PolicyViolation";

    private const string Probe = "src/Fixture.Trading/ConventionProbe.cs";

    private const string HomePolicy = """
        {
          "policy": {
            "allowOverride": false,
            "groups": { "functional": "off" },
            "rules": {
              "comments": "off",
              "stableNumbers": "reject",
              "typeContracts": { "action": "reject", "require": ["class *Handler => System.IDisposable"], "paths": ["src/"] },
              "memberOrder": { "action": "reject", "order": ["fields", "methods"], "paths": ["src/"] }
            },
            "bans": {
              "apis": { "P:System.Environment.StackTrace": { "message": "ask the trace service", "action": "reject", "paths": ["src/"], "except": ["src/Fixture.Trading/Trace*.cs"] } },
              "text": { "(?i)\\bdo not merge\\b": { "message": "finish it first", "action": "reject", "paths": ["*.md"] } },
              "paths": {
                "Directory.Build.props": { "message": "ask before a build setting moves", "action": "reject" },
                "**/*.g.cs": { "message": "run the generator", "action": "reject" },
                "src/Fixture.Trading/Fixture.Trading.csproj": { "message": "the project file is generated", "action": "reject" }
              }
            }
          }
        }
        """;

    private readonly string home = Path.Combine(Path.GetTempPath(), "terse-policy-conventions", Guid.NewGuid().ToString("N"));

    private readonly string root = Path.Combine(Path.GetTempPath(), "terse-policy-conventions-tree", Guid.NewGuid().ToString("N"));

    private TerseServerProcess policy = null!;

    public async ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(home);
        TerseTempSolution.Copy(TerseServerFixture.FixtureRoot, root);
        Directory.CreateDirectory(Path.Combine(root, ".git"));

        await File.WriteAllTextAsync(Path.Combine(home, ".terse.json"), HomePolicy, TestContext.Current.CancellationToken);

        policy = await TerseServerProcess.StartAsync(
            root,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(root, "FixtureSolution.slnx")],
            new Dictionary<string, string>(StringComparer.Ordinal) { ["TERSE_HOME"] = home },
            TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await policy.StopAsync();

        TerseTempSolution.Delete(home);
        TerseTempSolution.Delete(root);
    }

    [Fact]
    public async Task EditText_ThatShiftsTheValuesOfAPublicEnum_IsRejectedAndNothingLands()
    {
        var before = await File.ReadAllTextAsync(FullPath("src/Fixture.Trading/OrderSide.cs"), TestContext.Current.CancellationToken);
        var answer = await CallAsync("edit_text", new() { ["path"] = "src/Fixture.Trading/OrderSide.cs", ["oldText"] = "Buy", ["newText"] = "None,\n    Buy" });

        Assert.Contains(Violation, answer, StringComparison.Ordinal);
        Assert.Contains("TERSE174", answer, StringComparison.Ordinal);
        Assert.Contains("changes the value of Buy from 0 to 1 and 1 more behind it", answer, StringComparison.Ordinal);
        Assert.Equal(before, await File.ReadAllTextAsync(FullPath("src/Fixture.Trading/OrderSide.cs"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task EditText_ThatAppendsAnEnumMember_WouldLand() =>
        WouldLand(await CallAsync("edit_text", new() { ["path"] = "src/Fixture.Trading/OrderSide.cs", ["oldText"] = "Sell,", ["newText"] = "Sell,\n    Hold,", ["dryRun"] = true }), "+    Hold,");

    [Theory]
    [InlineData("public sealed class CloseHandler\n{\n    public int Size => 1;\n}\n", "TERSE177", "CloseHandler is no System.IDisposable")]
    [InlineData("public sealed class ConventionProbe\n{\n    public int Double(int amount) => amount * factor;\n\n    private readonly int factor = 2;\n}\n", "TERSE178", "factor stands below Double")]
    [InlineData("public sealed class ConventionProbe\n{\n    public string Read() => System.Environment.StackTrace;\n}\n", "TERSE163", "uses Environment.StackTrace, which bans.apis forbids")]
    public async Task WriteText_ForATypeThatBreaksAConvention_IsRejectedWithTheRule(string type, string id, string measured)
    {
        var answer = await CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "namespace Fixture.Trading;\n\n" + type });

        Assert.Contains(Violation, answer, StringComparison.Ordinal);
        Assert.Contains(id, answer, StringComparison.Ordinal);
        Assert.Contains(measured, answer, StringComparison.Ordinal);
        Assert.False(File.Exists(FullPath(Probe)));
    }

    [Fact]
    public async Task WriteText_UnderTheExceptOfABan_WouldLand() =>
        WouldLand(await CallAsync("write_text", new() { ["path"] = "src/Fixture.Trading/TraceProbe.cs", ["content"] = "namespace Fixture.Trading;\n\npublic sealed class TraceProbe\n{\n    public string Read() => System.Environment.StackTrace;\n}\n", ["dryRun"] = true, ["verbose"] = true }), "+public sealed class TraceProbe");

    [Theory]
    [InlineData("ConventionProbe.md", "# Plan\n\nDo not merge yet.\n", "TERSE172", "writes Do not merge, which bans.text forbids", "finish it first")]
    [InlineData("src/Fixture.Trading/ConventionProbe.g.cs", "namespace Fixture.Trading;\n", "TERSE173", "changes a file under **/*.g.cs, which bans.paths protects", "run the generator")]
    public async Task WriteText_ForForbiddenTextOrAProtectedFile_IsRejectedAndLeavesNoFile(string path, string content, string id, string measured, string fix)
    {
        var answer = await CallAsync("write_text", new() { ["path"] = path, ["content"] = content });

        Assert.Contains(Violation, answer, StringComparison.Ordinal);
        Assert.Contains(id, answer, StringComparison.Ordinal);
        Assert.Contains(measured, answer, StringComparison.Ordinal);
        Assert.Contains(fix, answer, StringComparison.Ordinal);
        Assert.False(File.Exists(FullPath(path)));
    }

    [Theory]
    [InlineData("project_set_property", "project", "src/Fixture.Trading/Fixture.Trading.csproj")]
    [InlineData("write_text", "path", "Directory.Build.props")]
    public async Task AToolWithoutAnOverride_ForAProtectedFile_RefusesAndLeavesItAsItWas(string tool, string argument, string path)
    {
        var before = await File.ReadAllTextAsync(FullPath(path), TestContext.Current.CancellationToken);
        var arguments = new Dictionary<string, object?> { [argument] = path };

        if (tool is "write_text")
            arguments["delete"] = true;
        else
            (arguments["name"], arguments["value"]) = ("Deterministic", "true");

        var answer = await CallAsync(tool, arguments);

        Assert.Contains(Violation, answer, StringComparison.Ordinal);
        Assert.Contains("bans.paths in .terse.json lists the file", answer, StringComparison.Ordinal);
        Assert.Equal(before, await File.ReadAllTextAsync(FullPath(path), TestContext.Current.CancellationToken));
    }

    private static void WouldLand(string answer, string added)
    {
        Assert.Contains(added, answer, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("would be rolled back", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("WARNING policy", answer, StringComparison.Ordinal);
    }

    private string FullPath(string relative) => Path.Combine(root, relative);

    private Task<string> CallAsync(string tool, Dictionary<string, object?> arguments) =>
        policy.CallAsync(tool, arguments, TestContext.Current.CancellationToken);
}
