using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.CodeAnalysis;
using TerseSharp.Server;

namespace TerseSharp.E2ETests;

public sealed class InstallCommandE2ETests : IDisposable
{
    private readonly string home = Path.Combine(Path.GetTempPath(), "terse-e2e", Guid.NewGuid().ToString());

    public InstallCommandE2ETests() => Directory.CreateDirectory(ConfigDirectory);

    [Fact]
    public async Task Install_WhenClaudeConfigDirectoryIsSet_WritesIntoTheConfigTheClientReads()
    {
        var output = await RunAsync("install", "--client", "claude-code");

        Assert.Contains(ConfigDirectory, output, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(home, ".claude.json")));
        Assert.Contains("terse-sharp", await File.ReadAllTextAsync(ClaudeConfig, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Install_WithTheSkill_WritesTheSkillUnderTheConfigDirectory()
    {
        await RunAsync("install", "--client", "claude-code", "--skill");

        Assert.True(File.Exists(Path.Combine(ConfigDirectory, "skills", "terse-sharp", "SKILL.md")));
    }

    [Fact]
    public async Task Install_WithTheGuard_RegistersTheFolderRulesHookForTerseCallsWritesAndCompaction()
    {
        await RunAsync("install", "--client", "claude-code", "--guard");

        var hooks = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(ConfigDirectory, "settings.json"), TestContext.Current.CancellationToken))!["hooks"]!;
        string[] events = ["PreToolUse", "PostToolUse", "SessionStart"];

        Assert.All(events, hookEvent => Assert.Contains("terse guard --folder-rules", hooks[hookEvent]!.ToJsonString(), StringComparison.Ordinal));
        Assert.Contains("compact", hooks["SessionStart"]!.ToJsonString(), StringComparison.Ordinal);
        Assert.Contains("mcp__.*[Tt]erse.*", hooks["PostToolUse"]!.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Install_WritesAHomePolicyConfigCarryingEveryRuleAtItsDefault()
    {
        var output = await RunAsync("install", "--client", "claude-code");

        var written = await File.ReadAllTextAsync(Path.Combine(home, ".terse.json"), TestContext.Current.CancellationToken);

        Assert.Contains("installed policy config -> ", output, StringComparison.Ordinal);
        Assert.Contains("\"comments\"", written, StringComparison.Ordinal);
        Assert.Contains("\"xmlDocs\"", written, StringComparison.Ordinal);
        Assert.Contains("\"cognitiveThreshold\"", written, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Install_ForAHomeConfigThatAlreadyDeclaresARule_KeepsTheDeclaredValueAndAddsTheRest()
    {
        var target = Path.Combine(home, ".terse.json");

        await File.WriteAllTextAsync(
            target,
            """{"policy":{"rules":{"comments":{"action":"reject"}}}}""",
            TestContext.Current.CancellationToken);

        await RunAsync("install", "--client", "claude-code");

        var written = await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken);

        Assert.Contains("\"reject\"", written, StringComparison.Ordinal);
        Assert.Contains("\"xmlDocs\"", written, StringComparison.Ordinal);
        Assert.Contains("\"nestingDepth\"", written, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Doctor_ReportsRegistrationAgainstTheConfigDirectoryInUse()
    {
        var workspace = Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx");
        var before = await RunAsync("doctor", "--workspace", workspace);

        await RunAsync("install", "--client", "claude-code");

        var after = await RunAsync("doctor", "--workspace", workspace);

        Assert.Contains("FAIL clients: terse-sharp not registered", before, StringComparison.Ordinal);
        Assert.Contains("OK   clients: claude-code -> " + ClaudeConfig, after, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Doctor_WhenAClientConfigIsNotValidJson_ReportsItInsteadOfCrashing()
    {
        await File.WriteAllTextAsync(ClaudeConfig, "{ // a comment\n}", TestContext.Current.CancellationToken);

        var output = await RunAsync("doctor", "--workspace", Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"));

        Assert.DoesNotContain("Unhandled exception", output, StringComparison.Ordinal);
        Assert.Contains("FAIL clients: terse-sharp not registered; invalid JSON in claude-code -> " + ClaudeConfig, output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Doctor_WhenAnotherClientConfigIsInvalid_StillReportsTheRegisteredClient()
    {
        var vsCodeConfig = Path.Combine(home, ".vscode", "mcp.json");

        Directory.CreateDirectory(Path.GetDirectoryName(vsCodeConfig)!);
        await File.WriteAllTextAsync(vsCodeConfig, "{ // a comment\n}", TestContext.Current.CancellationToken);
        await RunAsync("install", "--client", "claude-code");

        var output = await RunAsync("doctor", "--workspace", Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"));

        Assert.Contains("claude-code -> " + ClaudeConfig, output, StringComparison.Ordinal);
        Assert.Contains("invalid JSON in vscode -> " + vsCodeConfig, output, StringComparison.Ordinal);
    }

    public void Dispose() => Directory.Delete(home, recursive: true);

    private string ConfigDirectory => Path.Combine(home, ".claude-profile");

    private string ClaudeConfig => Path.Combine(ConfigDirectory, ".claude.json");

    private Task<string> RunAsync(params string[] arguments) => ReadAsync(Start(arguments));

    private static async Task<string> ReadAsync(ProcessStartInfo start)
    {
        var (output, error) = await SeparatedAsync(start);

        return output + error;
    }

    private ProcessStartInfo Start(string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = TerseServerFixture.FixtureRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        start.ArgumentList.Add(TerseServerFixture.ServerAssemblyPath());

        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        start.Environment["TERSE_HOME"] = home;
        start.Environment["CLAUDE_CONFIG_DIR"] = ConfigDirectory;

        return start;
    }

    private static async Task<(string Output, string Error)> SeparatedAsync(ProcessStartInfo start)
    {
        var (output, error, _) = await ExitedAsync(start);

        return (output, error);
    }

    [Fact]
    public async Task Call_WithAWorkspace_ReportsLoadAndCallTimeOnStandardErrorAndLeavesTheAnswerUntouched()
    {
        var (output, error) = await SeparatedAsync(Start(
        [
            "call",
        "get_file_outline",
        "--workspace",
        Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"),
        "--json",
        "{\"path\": \"src/Fixture.Trading/OrderService.cs\"}",
    ]));

        var fields = Assert.Single(
            error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            line => line.StartsWith("timing ", StringComparison.Ordinal)).Split(' ');

        Assert.Equal(3, fields.Length);
        Assert.StartsWith("loadMs=", fields[1], StringComparison.Ordinal);
        Assert.StartsWith("callMs=", fields[2], StringComparison.Ordinal);
        Assert.True(long.Parse(fields[1]["loadMs=".Length..], CultureInfo.InvariantCulture) > 0);
        Assert.True(long.Parse(fields[2]["callMs=".Length..], CultureInfo.InvariantCulture) >= 0);
        Assert.Contains("public bool Submit(Order order)", output, StringComparison.Ordinal);
        Assert.DoesNotContain("timing", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Call_WithoutAWorkspace_ReportsZeroLoadTime()
    {
        var (_, error) = await SeparatedAsync(Start(["call", "list_workspaces"]));

        Assert.Contains("timing loadMs=0 callMs=", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Call_RefusedBeforeItRuns_ReportsNoTiming()
    {
        var (output, error) = await SeparatedAsync(Start(["call", "grep_everything"]));

        Assert.Contains("no tool is named 'grep_everything'", output, StringComparison.Ordinal);
        Assert.DoesNotContain("timing", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Doctor_ReportsTheLiveTerseAndTesthostProcesses()
    {
        var output = await RunAsync("doctor", "--workspace", Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"));

        var line = output
            .Split('\n')
            .Single(candidate => candidate.StartsWith("OK   processes: ", StringComparison.Ordinal));

        Assert.True(
            line.EndsWith("a server started as 'dotnet terse.dll' is not listed", StringComparison.Ordinal)
                || line.Contains("stop them and re-run", StringComparison.Ordinal),
            line);
    }

    [Fact]
    public async Task Call_AgainstTheBinaryUnderTest_AnswersTheToolItNamesForTheWorkspaceItWasGiven()
    {
        var output = await RunAsync(
            "call",
            "get_file_outline",
            "--workspace",
            Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"),
            "--json",
            "{\"path\": \"src/Fixture.Trading/OrderService.cs\"}");

        Assert.Contains("OrderService.Submit", output, StringComparison.Ordinal);
        Assert.Contains("public bool Submit(Order order)", output, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Call_WithATheServerDoesNotAdvertise_NamesSomeThatItDoes()
    {
        var output = await RunAsync("call", "grep_everything");

        Assert.Contains("ERROR InvalidArgument", output, StringComparison.Ordinal);
        Assert.Contains("no tool is named 'grep_everything'", output, StringComparison.Ordinal);
        Assert.Contains("remedy:", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Call_WithoutARequiredArgument_NamesItRatherThanThrowing()
    {
        var output = await RunAsync(
            "call",
            "read_text",
            "--workspace",
            Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"));

        Assert.Contains("ERROR InvalidArgument", output, StringComparison.Ordinal);
        Assert.Contains("'path' is required", output, StringComparison.Ordinal);
        Assert.Contains("spelled path or paths", output, StringComparison.Ordinal);
        Assert.DoesNotContain("Unhandled exception", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Doctor_AttributesThePerCallFloorToTheOutlineTheCompileGateAndTheGitSpawn()
    {
        var output = await RunAsync("doctor", "--workspace", Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"));

        var line = output
            .Split('\n')
            .Single(candidate => candidate.StartsWith("OK   phases: ", StringComparison.Ordinal));

        Assert.Contains("widest=src", line, StringComparison.Ordinal);
        Assert.Contains(".cs ", line, StringComparison.Ordinal);
        Assert.DoesNotContain("obj", line, StringComparison.Ordinal);
        Assert.DoesNotContain(".Designer.cs", line, StringComparison.Ordinal);
        Assert.Contains("outlineMs=", line, StringComparison.Ordinal);
        Assert.Contains("gateMs=", line, StringComparison.Ordinal);
        Assert.Contains("diffMs=", line, StringComparison.Ordinal);
        Assert.DoesNotContain("outlineMs=0.00", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Doctor_NamesTheRunningAssemblyAndTheOneShotProbeCommand()
    {
        var output = await RunAsync("doctor", "--workspace", Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"));
        var assembly = output
            .Split('\n')
            .Select(line => line.IndexOf("assembly=", StringComparison.Ordinal) is var start and >= 0 ? line[(start + 9)..] : null)
            .FirstOrDefault(value => value is { Length: > 0 });

        Assert.NotNull(assembly);
        Assert.StartsWith(TerseServerFixture.ServerAssemblyPath(), assembly, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("call <tool> --workspace <solution> --json", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Doctor_FromTheApphost_PrintsAProbeCommandThatDoesNotGoThroughTheMuxer()
    {
        var apphost = Apphost();

        Assert.True(File.Exists(apphost), "the apphost is missing: " + apphost);

        var start = new ProcessStartInfo(apphost)
        {
            WorkingDirectory = TerseServerFixture.FixtureRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        start.ArgumentList.Add("doctor");
        start.ArgumentList.Add("--workspace");
        start.ArgumentList.Add(Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"));
        start.Environment["TERSE_HOME"] = home;
        start.Environment["CLAUDE_CONFIG_DIR"] = ConfigDirectory;

        var output = await ReadAsync(start);

        Assert.Contains("assembly=" + apphost, output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("probe: dotnet ", output, StringComparison.Ordinal);
        Assert.Contains("call <tool> --workspace <solution> --json", output, StringComparison.Ordinal);
    }

    private static string Apphost()
    {
        var assembly = TerseServerFixture.ServerAssemblyPath();

        return OperatingSystem.IsWindows()
            ? Path.ChangeExtension(assembly, ".exe")
            : Path.Combine(Path.GetDirectoryName(assembly)!, Path.GetFileNameWithoutExtension(assembly));
    }

    [Fact]
    public async Task Doctor_ComparesTheRoslynThisBuildCarriesAgainstTheOneTheSdkCarries()
    {
        var output = await RunAsync("doctor", "--workspace", Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"));

        Assert.Contains("roslyn: terse carries Microsoft.CodeAnalysis ", output, StringComparison.Ordinal);
        Assert.Contains("the selected SDK carries ", output, StringComparison.Ordinal);
        Assert.Contains("OK   roslyn:", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Doctor_ReportsWhetherTheGuardCoversThisTreesMeasuredBreachClasses()
    {
        var output = await RunAsync("doctor", "--workspace", Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"));

        Assert.Contains("guard coverage: read-cs=denied", output, StringComparison.Ordinal);
        Assert.Contains("git-status=denied", output, StringComparison.Ordinal);
        Assert.Contains("OK   guard coverage:", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Doctor_SeparatesTheOncePerLoadCompilationFromThePerCallPhases()
    {
        var output = await RunAsync("doctor", "--workspace", Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"));
        var line = output.Split('\n').Single(candidate => candidate.Contains(" phases: ", StringComparison.Ordinal));

        Assert.Contains("realizeMs=", line, StringComparison.Ordinal);
        Assert.True(Phase(line, "realizeMs") > Phase(line, "outlineMs"), line);
        Assert.True(Phase(line, "outlineMs") > 0, line);
    }

    private static double Phase(string line, string name)
    {
        var start = line.IndexOf(name, StringComparison.Ordinal) + name.Length + 1;
        var end = line.IndexOf(' ', start);

        return double.Parse(end < 0 ? line[start..] : line[start..end], CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task Call_WithAnArgumentTheToolDoesNotDeclare_RefusesItExactlyAsTheServerWould()
    {
        var output = await RunAsync(
            "call",
            "analyze",
            "--workspace",
            Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"),
            "--json",
            "{\"threshold\": \"info\"}");

        Assert.Contains("ERROR InvalidArgument", output, StringComparison.Ordinal);
        Assert.Contains("analyze rejected the call: unrecognized threshold", output, StringComparison.Ordinal);
        Assert.Contains("minSeverity", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheVeryFirstCallOfAProcess_AlreadyCarriesTheAbsentGuardWarning()
    {
        var server = await TerseServerProcess.StartAsync(
            TerseServerFixture.FixtureRoot,
            [
                TerseServerFixture.ServerAssemblyPath(),
            "serve",
            "--workspace",
            Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"),
            ],
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["TERSE_HOME"] = home,
                ["CLAUDE_CONFIG_DIR"] = ConfigDirectory,
                ["TERSE_UPDATE"] = "0",
            },
            TestContext.Current.CancellationToken);

        try
        {
            var first = await server.CallAsync(
                "workspace_status",
                [with(StringComparer.Ordinal)],
                TestContext.Current.CancellationToken);

            Assert.Contains("WARNING guard=absent", first, StringComparison.Ordinal);
            Assert.Contains("terse install --guard", first, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task TheFirstNonStatusAnswer_CarriesTheAbsentGuardWarningOnce()
    {
        var server = await TerseServerProcess.StartAsync(
            TerseServerFixture.FixtureRoot,
            [
                TerseServerFixture.ServerAssemblyPath(),
            "serve",
            "--workspace",
            Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"),
            ],
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["TERSE_HOME"] = home,
                ["CLAUDE_CONFIG_DIR"] = ConfigDirectory,
                ["TERSE_UPDATE"] = "0",
                ["TERSE_FIRST_NOTICE"] = "1",
            },
            TestContext.Current.CancellationToken);

        try
        {
            var first = await server.CallAsync("find_files", new() { ["glob"] = "*.slnx" }, TestContext.Current.CancellationToken);
            var second = await server.CallAsync("find_files", new() { ["glob"] = "*.slnx" }, TestContext.Current.CancellationToken);

            Assert.Contains("WARNING guard=absent", first, StringComparison.Ordinal);
            Assert.DoesNotContain("WARNING guard=absent", second, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task Call_WorkspaceStatus_AnswersWhatTheAdvertisedSurfaceCostsWithoutAnMcpSession()
    {
        var solution = Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx");
        var quiet = await RunAsync("call", "workspace_status", "--workspace", solution);
        var verbose = await RunAsync("call", "workspace_status", "--workspace", solution, "--json", "{\"verbose\": true}");
        var reading = Advertised(quiet);

        Assert.Equal(
            ToolCoverageE2ETests.ExercisedCount - ToolCoverageE2ETests.RazorCount,
            int.Parse(reading.Split(' ')[0], CultureInfo.InvariantCulture));

        Assert.EndsWith(" tokens", reading, StringComparison.Ordinal);
        Assert.DoesNotContain("surface=", quiet, StringComparison.Ordinal);
        Assert.Contains(
            string.Create(CultureInfo.InvariantCulture, $"surface={ToolCoverageE2ETests.ExercisedCount} tools "),
            verbose,
            StringComparison.Ordinal);

        Assert.Contains("toolDescriptions=", verbose, StringComparison.Ordinal);
        Assert.Contains("parameterDescriptions=", verbose, StringComparison.Ordinal);
    }

    private static string Advertised(string output) => output
        .Split('\n')
        .Select(line => line.TrimEnd('\r'))
        .Single(line => line.StartsWith("advertised=", StringComparison.Ordinal))["advertised=".Length..];

    [Fact]
    public async Task Call_WithAnObservedSiblingSpelling_BindsItExactlyAsTheServerWould()
    {
        var output = await RunAsync(
            "call",
            "list_projects",
            "--workspace",
            Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"),
            "--json",
            "{\"contains\": \"Trading\"}");

        Assert.DoesNotContain("InvalidArgument", output, StringComparison.Ordinal);
        Assert.Contains("Fixture.Trading", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Call_WorkspaceStatusWithTools_PricesEveryPromotedExampleToolExactlyAsTheStdioSessionDoes()
    {
        var solution = Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx");
        var called = await RunAsync("call", "workspace_status", "--workspace", solution, "--json", "{\"tools\": true}");
        var server = await TerseServerProcess.StartAsync(
            TerseServerFixture.FixtureRoot,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", solution],
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["TERSE_HOME"] = home,
                ["CLAUDE_CONFIG_DIR"] = ConfigDirectory,
                ["TERSE_UPDATE"] = "0",
            },
            TestContext.Current.CancellationToken);

        try
        {
            await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

            var served = await server.CallAsync(
                "workspace_status",
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["tools"] = true },
                TestContext.Current.CancellationToken);

            Assert.True(ToolExamples.Promoted.Count >= 3, "the promoted set went vacuous");

            foreach (var name in ToolExamples.Promoted)
                Assert.Equal(PricedLine(served, name), PricedLine(called, name));
        }
        finally
        {
            await server.StopAsync();
        }
    }

    private static string PricedLine(string output, string tool) => output
        .Split('\n')
        .Select(line => line.TrimEnd('\r'))
        .Single(line => line.StartsWith("  " + tool + " ", StringComparison.Ordinal));

    [Fact]
    public async Task Call_WithAMisspelledParameterWhoseStringReadsAsAnArray_IsSteeredToTheArrayParameterExactlyAsTheServerWould()
    {
        var output = await RunAsync("call", "search_symbols", "--json", "{\"querys\": \"[\\\"OrderService\\\"]\"}");

        Assert.Contains("unrecognized querys", output, StringComparison.Ordinal);
        Assert.Contains("querys -> queries?", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Call_WithANearMissNameOnAReadTool_BindsItExactlyAsTheServerWould()
    {
        var output = await RunAsync(
            "call",
            "search_symbols",
            "--workspace",
            Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"),
            "--json",
            "{\"name\": \"OrderService\"}");

        Assert.Contains("OrderService.cs", output, StringComparison.Ordinal);
        Assert.Contains("bound name -> query", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Call_WithTheArgumentsInAFile_AnswersExactlyAsTheInlineObjectDoes()
    {
        Directory.CreateDirectory(home);
        var arguments = Path.Combine(home, "call-arguments.json");
        await File.WriteAllTextAsync(arguments, "{\"path\": \"src/Fixture.Trading/OrderService.cs\"}", TestContext.Current.CancellationToken);

        var output = await RunAsync(
            "call",
            "get_file_outline",
            "--workspace",
            Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"),
            "--json",
            "@" + arguments);

        Assert.Contains("OrderService.Submit", output, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Call_WithTheArgumentsInAFileThatDoesNotExist_RefusesItBeforeLoadingAnything()
    {
        var (output, error) = await SeparatedAsync(Start(["call", "get_file_outline", "--json", "@" + Path.Combine(home, "absent.json")]));

        Assert.Contains("ERROR InvalidArgument", output, StringComparison.Ordinal);
        Assert.Contains("absent.json: file not found", output, StringComparison.Ordinal);
        Assert.DoesNotContain("timing", error, StringComparison.Ordinal);
    }

    private const string BatchTool = "batch";

    [Fact]
    public async Task Call_Batch_LoadsTheWorkspaceOnceAndAnswersEveryCallUnderItsOwnHeading()
    {
        var (output, error) = await SeparatedAsync(Start(
        [
            "call",
            BatchTool,
            "--workspace",
            Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"),
            "--json",
            "[{\"tool\": \"get_file_outline\", \"arguments\": {\"path\": \"src/Fixture.Trading/OrderService.cs\"}}, {\"tool\": \"grep_nothing\"}, {\"tool\": \"search_symbols\", \"arguments\": {\"query\": \"OrderService\"}}]",
        ]));
        var timings = error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(line => line.StartsWith("timing ", StringComparison.Ordinal)).ToArray();
        var second = output.IndexOf("call 2/3 grep_nothing", StringComparison.Ordinal);
        var third = output.IndexOf("call 3/3 search_symbols", StringComparison.Ordinal);

        Assert.StartsWith("call 1/3 get_file_outline", output, StringComparison.Ordinal);
        Assert.True(second > 0 && third > second, output);
        Assert.Contains("Submit(Order order)", output[..second], StringComparison.Ordinal);
        Assert.Contains("no tool is named 'grep_nothing'", output[second..third], StringComparison.Ordinal);
        Assert.Contains("OrderService.cs", output[third..], StringComparison.Ordinal);
        Assert.Equal(2, timings.Length);
        Assert.DoesNotContain("loadMs=0 ", timings[0], StringComparison.Ordinal);
        Assert.StartsWith("timing loadMs=0 ", timings[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Call_Batch_RunsItsCallsInOrderSoALaterOneReadsWhatAnEarlierOneWrote()
    {
        var note = Path.Combine(home, "batch-note.txt").Replace('\\', '/');
        var output = await RunAsync(
            "call",
            BatchTool,
            "--workspace",
            Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"),
            "--json",
            "[{\"tool\": \"write_text\", \"arguments\": {\"path\": \"" + note + "\", \"content\": \"written by call one\", \"force\": true}}, {\"tool\": \"read_text\", \"arguments\": {\"path\": \"" + note + "\"}}]");

        Assert.Contains("written by call one", output[output.IndexOf("call 2/2 read_text", StringComparison.Ordinal)..], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Call_BatchThatCannotBeRead_IsRefusedBeforeLoadingAnything()
    {
        var (output, error) = await SeparatedAsync(Start(["call", BatchTool, "--json", "[{\"tool\": \"read_text\", \"path\": \"README.md\"}]"]));

        Assert.StartsWith("ERROR InvalidArgument: call 1 carries 'path' beside tool and arguments", output, StringComparison.Ordinal);
        Assert.DoesNotContain("loadMs", error, StringComparison.Ordinal);
    }

    private static async Task<(string Output, string Error, int Exit)> ExitedAsync(ProcessStartInfo start)
    {
        using var process = Process.Start(start) ?? throw new InvalidOperationException("dotnet did not start");

        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);

        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        return (await output, await error, process.ExitCode);
    }

    [Theory]
    [InlineData("[{\"tool\": \"search_symbols\", \"arguments\": {\"query\": \"OrderService\"}}, {\"tool\": \"list_projects\"}]", 0)]
    [InlineData("[{\"tool\": \"grep_nothing\"}, {\"tool\": \"list_projects\"}]", 1)]
    [InlineData("[{\"tool\": \"get_symbol\", \"arguments\": {\"symbolId\": \"T:Fixture.Trading.NoSuchType\"}}, {\"tool\": \"list_projects\"}]", 1)]
    public async Task Call_Batch_ExitsWithOneWhenACallWasRefusedOrItsToolAnsweredAnError(string calls, int expected)
    {
        var (output, _, exit) = await ExitedAsync(Start(["call", BatchTool, "--workspace", Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"), "--json", calls]));

        Assert.Contains("call 2/2 ", output, StringComparison.Ordinal);
        Assert.Contains("Fixture.Trading", output[output.IndexOf("call 2/2 ", StringComparison.Ordinal)..], StringComparison.Ordinal);
        Assert.Equal(expected, exit);
    }
}
