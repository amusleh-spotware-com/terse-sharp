using System.Diagnostics;
using System.Text.Json;

namespace TerseSharp.E2ETests;

public sealed class ReportCommandE2ETests : IDisposable
{
    private const string Secret = "SecretPayment";

    private readonly string home = Path.Combine(Path.GetTempPath(), "terse-e2e", Guid.NewGuid().ToString("N"));

    public ReportCommandE2ETests() => Directory.CreateDirectory(home);

    public void Dispose() => TerseTempSolution.Delete(home);

    [Fact]
    public async Task Report_OverASessionAndALiveServersOwnLog_WritesAShareableSummaryAndPrivateEvidence()
    {
        var session = await SessionAsync();

        await ServeAsync([]);

        var (output, exit) = await RunAsync("report", "--days", "2");
        var folder = Assert.Single(Directory.GetDirectories(Path.Combine(home, ".terse", "reports")));
        var summary = await ReadAsync(Path.Combine(folder, "summary.md"));
        var evidence = await ReadAsync(Path.Combine(folder, "evidence.md"));

        Assert.Equal(0, exit);
        Assert.StartsWith("1 session file(s), 1 TerseSharp call(s), 2 day(s) - nothing was sent", output, StringComparison.Ordinal);
        Assert.Contains("| `find_usages` | SymbolNotFound | 1 | 100.0% | 1 |", summary, StringComparison.Ordinal);
        Assert.Matches(@"\| `get_symbol` \| \S+ \| 1 \| 1 \| 0 \| \d+\.\d s \|", summary);
        Assert.DoesNotContain(Secret, summary, StringComparison.Ordinal);
        Assert.DoesNotContain("find_files", summary, StringComparison.Ordinal);
        Assert.Contains("- " + session + ":1  ", evidence, StringComparison.Ordinal);
        Assert.True(Directory.Exists(Path.Combine(folder, "drafts")));
    }

    [Fact]
    public async Task Serve_LogsToolOutcomeVersionAndTimeAndNeverAnArgument_AndNothingWhenTurnedOff()
    {
        await ServeAsync(new() { ["TERSE_CALL_LOG"] = "0" });

        Assert.False(Directory.Exists(CallFolder));

        await ServeAsync([]);

        var lines = await File.ReadAllLinesAsync(Assert.Single(Directory.GetFiles(CallFolder)), TestContext.Current.CancellationToken);
        var calls = lines.Select(line => JsonElement.Parse(line)).ToArray();

        Assert.Equal(["find_files ok", "get_symbol SymbolNotFound"], calls.Select(call => call.GetProperty("Tool").GetString() + " " + call.GetProperty("Outcome").GetString()));
        Assert.All(calls, call => Assert.Equal(["At", "Version", "Tool", "Outcome", "Milliseconds", "Exact", "AllocatedKb"], call.EnumerateObject().Select(field => field.Name)));
        Assert.DoesNotContain(Secret, string.Concat(lines), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Report_WithNothingToRead_SaysSoAndWritesNoFolder()
    {
        var (output, exit) = await RunAsync("report");

        Assert.Equal(0, exit);
        Assert.StartsWith("no TerseSharp call found in the last 7 day(s)", output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(home, ".terse", "reports")));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("91")]
    public async Task Report_ForAWindowOutOfRange_IsRefused(string days)
    {
        var (output, exit) = await RunAsync("report", "--days", days);

        Assert.Equal(1, exit);
        Assert.Contains("--days takes 1 to 90", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Submit_WithoutATerminal_IsRefusedSoAnAgentCannotSend()
    {
        var draft = Path.Combine(home, "1.md");

        await File.WriteAllTextAsync(draft, "# find_usages misses a caller\n\n### Reproduction\nx\n### Actual\nx\n### Expected\nx\n", TestContext.Current.CancellationToken);

        var (output, exit) = await RunAsync("report", "submit", draft);

        Assert.Equal(1, exit);
        Assert.Contains("a person has to read and approve each text", output, StringComparison.Ordinal);
        Assert.True(File.Exists(draft));
    }

    [Fact]
    public async Task Install_WithTheSkill_AlsoWritesTheReportCommandWhichOnlyTheUserCanStart()
    {
        await RunAsync("install", "--client", "claude-code", "--skill");

        var skill = await ReadAsync(Path.Combine(home, ".claude", "skills", "terse-report", "SKILL.md"));

        Assert.StartsWith("---\nname: terse-report\n", skill.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("disable-model-invocation: true", skill, StringComparison.Ordinal);
        Assert.Contains("terse report --days", skill, StringComparison.Ordinal);
    }

    private string CallFolder => Path.Combine(home, ".terse", "calls");

    private static Task<string> ReadAsync(string path) => File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

    private async Task<string> SessionAsync()
    {
        var path = Path.Combine(home, ".claude", "projects", "C--work-App", "one.jsonl");
        var at = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(
            path,
            $$$"""
            {"type":"assistant","timestamp":"{{{at}}}","message":{"content":[{"type":"tool_use","id":"a","name":"mcp__terse-sharp__find_usages","input":{"symbolId":"{{{Secret}}}"} }]}}
            {"type":"user","timestamp":"{{{at}}}","message":{"content":[{"type":"tool_result","tool_use_id":"a","content":[{"type":"text","text":"ERROR SymbolNotFound: no symbol '{{{Secret}}}'"}]}]}}
            {"type":"assistant","timestamp":"{{{at}}}","message":{"content":[{"type":"tool_use","id":"b","name":"Grep","input":{} }]}}
            """,
            TestContext.Current.CancellationToken);

        return path;
    }

    private async Task ServeAsync(Dictionary<string, string> environment)
    {
        environment["TERSE_HOME"] = home;

        var server = await TerseServerProcess.StartAsync(
            TerseServerFixture.FixtureRoot,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--workspace", Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx")],
            environment,
            TestContext.Current.CancellationToken);

        try
        {
            await server.CallAsync("find_files", new() { ["glob"] = "*.slnx" }, TestContext.Current.CancellationToken);
            await server.CallAsync("get_symbol", new() { ["symbolId"] = Secret }, TestContext.Current.CancellationToken);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    private async Task<(string Output, int Exit)> RunAsync(params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = home,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        start.ArgumentList.Add(TerseServerFixture.ServerAssemblyPath());

        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        start.Environment["TERSE_HOME"] = home;
        start.Environment.Remove("CLAUDE_CONFIG_DIR");

        using var process = Process.Start(start) ?? throw new InvalidOperationException("dotnet did not start");

        process.StandardInput.Close();

        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);

        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        return (await output + await error, process.ExitCode);
    }
}
