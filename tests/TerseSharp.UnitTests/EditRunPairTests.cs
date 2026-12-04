using System.Reflection;
using System.Text.Json.Nodes;
using ModelContextProtocol.Server;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

[Collection(nameof(RepeatSteerCollection))]
public sealed class EditRunPairTests
{
    private const string LogFileName = "batch-edit-run.log";

    [Theory]
    [InlineData("replace_symbol", """{"symbolId":"A.B"}""", "run_tests")]
    [InlineData("edit_text", """{"edits":[{"path":"src/A.cs"}]}""", "build")]
    public async Task RunAsync_ForARunSentOneMessageAfterAnEdit_SaysToSendBothInOneMessage(string edit, string input, string run)
    {
        var (context, logged) = await AfterAsync(Batch("abc", Call(edit, input)), Batch("abc", Call(run)));

        Assert.Contains("send the .cs edit and its run_tests or build in ONE message, edit first", context, StringComparison.Ordinal);
        Assert.EndsWith(" abc id-" + run + " nudged", Assert.Single(logged), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_ForAHeldOutSession_LogsTheEditRunPairAndInjectsNothing()
    {
        var (context, logged) = await AfterAsync(Batch("test", Call("replace_symbol")), Batch("test", Call("run_tests")));

        Assert.Null(context);
        Assert.EndsWith(" test id-run_tests held", Assert.Single(logged), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("edit_text", """{"path":"README.md"}""")]
    [InlineData("replace_symbol", """{"symbolId":"A.B","dryRun":true}""")]
    [InlineData("get_symbol_source", """{"symbolId":"A.B"}""")]
    public async Task RunAsync_ForARunAfterAnythingButALandedCodeEdit_InjectsNothing(string first, string input)
    {
        var (context, logged) = await AfterAsync(Batch("abc", Call(first, input)), Batch("abc", Call("run_tests")));

        Assert.Null(context);
        Assert.Empty(logged);
    }

    [Fact]
    public async Task RunAsync_WhenTheEditAndItsRunShareOneMessage_InjectsNothing()
    {
        var (context, logged) = await AfterAsync(Batch("abc", Call("replace_symbol"), Call("run_tests")), Batch("abc", Call("build")));

        Assert.Null(context);
        Assert.Empty(logged);
    }

    private static string Call(string tool, string input = "{}") =>
        $$"""{"tool_name":"mcp__terse-sharp__{{tool}}","tool_use_id":"id-{{tool}}","tool_input":{{input}}}""";

    private static string Batch(string session, params string[] calls) =>
        $$"""{"session_id":"{{session}}","tool_calls":[{{string.Join(',', calls)}}]}""";

    private static async Task<(string? Context, string[] Logged)> AfterAsync(string first, string second)
    {
        var home = Directory.CreateTempSubdirectory("terse-pair-");

        try
        {
            await ContextAsync(home.FullName, first);
            var context = await ContextAsync(home.FullName, second);
            var log = Path.Join(home.FullName, ".terse", LogFileName);

            return (context, File.Exists(log) ? await File.ReadAllLinesAsync(log, TestContext.Current.CancellationToken) : []);
        }
        finally
        {
            home.Delete(recursive: true);
        }
    }

    private static async Task<string?> ContextAsync(string home, string payload)
    {
        using var output = new StringWriter();

        await BatchNudge.RunAsync(new StringReader(payload), output, home, TestContext.Current.CancellationToken);

        var text = output.ToString();

        return text.Length is 0 ? null : JsonNode.Parse(text)!["hookSpecificOutput"]!["additionalContext"]!.GetValue<string>();
    }

    [Fact]
    public void EveryToolTheNudgePairs_IsDeclaredWithoutAReadOnlyHint_SoTheClientRunsThemInOrder()
    {
        var ordered = typeof(ToolGuard).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance))
            .Select(method => method.GetCustomAttribute<McpServerToolAttribute>())
            .OfType<McpServerToolAttribute>()
            .Where(attribute => !attribute.ReadOnly)
            .Select(attribute => attribute.Name)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

        Assert.Contains("run_tests", EditRunPair.Ordered);
        Assert.Contains("build", EditRunPair.Ordered);
        Assert.All(EditRunPair.Ordered, tool => Assert.Contains(tool, ordered));
    }
}
