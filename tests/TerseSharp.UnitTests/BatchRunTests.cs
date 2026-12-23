using System.Text.Json.Nodes;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

[Collection(nameof(RepeatSteerCollection))]
public sealed class BatchRunTests
{
    [Fact]
    public async Task RunAsync_ForASecondSingleReadOfTheSameTool_InjectsTheFilledPluralCallBeforeTheNudge()
    {
        var home = Directory.CreateTempSubdirectory("terse-plural-");

        try
        {
            Assert.Null(await ContextAfterAsync(home.FullName, Payload("abc", "toolu_1", "read_text", """{"path":"src/A.cs"}""")));
            Assert.Equal(
                "2 read_text calls in a row - these are ONE call: paths=[\"src/A.cs\", \"src/B.cs\"]\n" + BatchNudge.Nudge,
                await ContextAfterAsync(home.FullName, Payload("abc", "toolu_2", "read_text", """{"path":"src/B.cs"}""")));
        }
        finally
        {
            home.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task RunAsync_ForTwoSingleRunTestsCallsSharingAProject_InjectsTheTestsBatchAlone()
    {
        var home = Directory.CreateTempSubdirectory("terse-plural-");

        try
        {
            Assert.Null(await ContextAfterAsync(home.FullName, Payload("abc", "t1", "run_tests", """{"project":"tests/U.csproj","test":"Ns.ATests"}""")));
            Assert.Equal(
                "2 run_tests calls in a row - these are ONE call: tests=[\"Ns.ATests\", \"Ns.BTests\"]",
                await ContextAfterAsync(home.FullName, Payload("abc", "t2", "run_tests", """{"project":"tests/U.csproj","test":"Ns.BTests"}""")));
        }
        finally
        {
            home.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task RunAsync_ForAHeldOutSession_InjectsNoPluralCallButLogsItHeld()
    {
        var home = Directory.CreateTempSubdirectory("terse-plural-");

        try
        {
            Assert.Null(await ContextAfterAsync(home.FullName, Payload("test", "t1", "run_tests", """{"test":"Ns.ATests"}""")));
            Assert.Null(await ContextAfterAsync(home.FullName, Payload("test", "t2", "run_tests", """{"test":"Ns.BTests"}""")));

            var logged = await File.ReadAllLinesAsync(Path.Combine(home.FullName, ".terse", BatchRun.LogFileName), TestContext.Current.CancellationToken);
            Assert.EndsWith(" test t2 held", Assert.Single(logged), StringComparison.Ordinal);
        }
        finally
        {
            home.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task RunAsync_WhenABatchOfTwoCallsSitsBetween_ForgetsTheRunAndInjectsNoPluralCall()
    {
        var home = Directory.CreateTempSubdirectory("terse-plural-");

        try
        {
            await ContextAfterAsync(home.FullName, Payload("abc", "t1", "run_tests", """{"test":"Ns.ATests"}"""));
            await ContextAfterAsync(home.FullName, """{"session_id":"abc","tool_calls":[{"tool_name":"mcp__terse-sharp__build"},{"tool_name":"mcp__terse-sharp__build"}]}""");

            Assert.Null(await ContextAfterAsync(home.FullName, Payload("abc", "t3", "run_tests", """{"test":"Ns.BTests"}""")));
        }
        finally
        {
            home.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task RunAsync_ForAThirdSingleCallOfTheSameRun_InjectsThePluralCallOnlyOnce()
    {
        var home = Directory.CreateTempSubdirectory("terse-plural-");

        try
        {
            await ContextAfterAsync(home.FullName, Payload("abc", "t1", "run_tests", """{"test":"Ns.ATests"}"""));
            Assert.NotNull(await ContextAfterAsync(home.FullName, Payload("abc", "t2", "run_tests", """{"test":"Ns.BTests"}""")));
            Assert.Null(await ContextAfterAsync(home.FullName, Payload("abc", "t3", "run_tests", """{"test":"Ns.CTests"}""")));
        }
        finally
        {
            home.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task RunAsync_ForASecondSingleBashCallInARow_InjectsTheShellNudgeOnceAndLogsItsArm()
    {
        var home = Directory.CreateTempSubdirectory("terse-plural-");

        try
        {
            Assert.Null(await ContextAfterAsync(home.FullName, Shell("abc", "b1", "echo a")));
            Assert.Equal(BatchRun.ShellNudge, await ContextAfterAsync(home.FullName, Shell("abc", "b2", "cat notes.txt")));
            Assert.Null(await ContextAfterAsync(home.FullName, Shell("abc", "b3", "echo c")));
            Assert.EndsWith(" abc b2 nudged", Assert.Single(await LoggedAsync(home)), StringComparison.Ordinal);
        }
        finally
        {
            home.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task RunAsync_ForTwoSingleBashCallsInAHeldOutSession_InjectsNothingButLogsItHeld()
    {
        var home = Directory.CreateTempSubdirectory("terse-plural-");

        try
        {
            Assert.Null(await ContextAfterAsync(home.FullName, Shell("test", "b1", "ls")));
            Assert.Null(await ContextAfterAsync(home.FullName, Shell("test", "b2", "pwd")));
            Assert.EndsWith(" test b2 held", Assert.Single(await LoggedAsync(home)), StringComparison.Ordinal);
        }
        finally
        {
            home.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task RunAsync_ForASecondBashCallNamingWhatTheFirstPrinted_InjectsNoShellNudge()
    {
        var home = Directory.CreateTempSubdirectory("terse-plural-");

        try
        {
            Assert.Null(await ContextAfterAsync(home.FullName, ShellAnswered("abc", "b1", "git status --short", " M src/Views/GdiHost.cs")));
            Assert.Null(await ContextAfterAsync(home.FullName, Shell("abc", "b2", "git log -3 -- src/Views/GdiHost.cs")));
        }
        finally
        {
            home.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task RunAsync_ForASecondBashCallThatIsNotReadOnly_InjectsNoShellNudge()
    {
        var home = Directory.CreateTempSubdirectory("terse-plural-");

        try
        {
            Assert.Null(await ContextAfterAsync(home.FullName, Shell("abc", "b1", "echo a")));
            Assert.Null(await ContextAfterAsync(home.FullName, Shell("abc", "b2", "dotnet pack src/App")));
        }
        finally
        {
            home.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task RunAsync_ForTwoIndependentReadOnlyBashCallsWithAnswers_StillInjectsTheShellNudge()
    {
        var home = Directory.CreateTempSubdirectory("terse-plural-");

        try
        {
            Assert.Null(await ContextAfterAsync(home.FullName, ShellAnswered("abc", "b1", "git status --short", " M src/Views/GdiHost.cs")));
            Assert.Equal(BatchRun.ShellNudge, await ContextAfterAsync(home.FullName, Shell("abc", "b2", "git log -3")));
        }
        finally
        {
            home.Delete(recursive: true);
        }
    }

    private static string ShellAnswered(string session, string id, string command, string response) =>
        $$$"""{"session_id":"{{{session}}}","tool_calls":[{"tool_name":"Bash","tool_use_id":"{{{id}}}","tool_input":{"command":"{{{command}}}"},"tool_response":{"stdout":"{{{response}}}"}}]}""";

    [Fact]
    public async Task RunAsync_ForABashCallAfterATerseRead_InjectsNoShellNudge()
    {
        var home = Directory.CreateTempSubdirectory("terse-plural-");

        try
        {
            Assert.Null(await ContextAfterAsync(home.FullName, Shell("abc", "b1", "git log -1")));
            Assert.Null(await ContextAfterAsync(home.FullName, Payload("abc", "t2", "search_symbols", """{"query":"Order"}""")));
            Assert.Null(await ContextAfterAsync(home.FullName, Shell("abc", "b3", "date")));
        }
        finally
        {
            home.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task RunAsync_WhenABashCallSitsBetweenTwoSingleReads_ForgetsTheReadRun()
    {
        var home = Directory.CreateTempSubdirectory("terse-plural-");

        try
        {
            Assert.Null(await ContextAfterAsync(home.FullName, Payload("abc", "t1", "get_file_outline", """{"path":"src/A.cs"}""")));
            Assert.Null(await ContextAfterAsync(home.FullName, Shell("abc", "b2", "whoami")));
            Assert.Null(await ContextAfterAsync(home.FullName, Payload("abc", "t3", "get_file_outline", """{"path":"src/B.cs"}""")));
        }
        finally
        {
            home.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task RunAsync_ForASecondReadNamingWhatTheFirstAnswered_InjectsNoNudge()
    {
        var home = Directory.CreateTempSubdirectory("terse-plural-");

        try
        {
            Assert.Null(await ContextAfterAsync(home.FullName, Answered("t1", "find_files", """{"glob":"**/*Bond*.cs"}""", "src/Domain/BondDetails.cs")));
            Assert.Null(await ContextAfterAsync(home.FullName, Answered("t2", "get_file_outline", """{"path":"src/Domain/BondDetails.cs"}""", "BondDetails.Accrue(decimal)")));
            Assert.Null(await ContextAfterAsync(home.FullName, Answered("t3", "get_symbol_source", """{"symbolId":"BondDetails.Accrue"}""", "return 1;")));
        }
        finally
        {
            home.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task RunAsync_ForALongRunOfSingleIndependentReads_BacksOffInsteadOfNudgingEveryOne()
    {
        string[] tools = ["search_symbols", "find_usages", "history", "changed_files"];
        var home = Directory.CreateTempSubdirectory("terse-plural-");

        try
        {
            List<int> nudged = [];

            for (var call = 0; call < 40; call++)
            {
                if (await ContextAfterAsync(home.FullName, Payload("abc", "t", tools[call % tools.Length], "{}")) is not null)
                    nudged.Add(call);
            }

            Assert.Equal([1, 2, 4, 8, 16, 32], nudged);
        }
        finally
        {
            home.Delete(recursive: true);
        }
    }

    private static string Answered(string id, string tool, string input, string answer) =>
        $$"""{"session_id":"abc","tool_calls":[{"tool_name":"mcp__terse-sharp__{{tool}}","tool_use_id":"{{id}}","tool_input":{{input}},"tool_response":[{"type":"text","text":"{{answer}}"}]}]}""";

    private static string Shell(string session, string id, string command) =>
        $$$"""{"session_id":"{{{session}}}","tool_calls":[{"tool_name":"Bash","tool_use_id":"{{{id}}}","tool_input":{"command":"{{{command}}}"}}]}""";

    private static Task<string[]> LoggedAsync(DirectoryInfo home) =>
        File.ReadAllLinesAsync(Path.Combine(home.FullName, ".terse", BatchRun.LogFileName), TestContext.Current.CancellationToken);

    private static string Payload(string session, string id, string tool, string input) =>
        $$"""{"session_id":"{{session}}","tool_calls":[{"tool_name":"mcp__terse-sharp__{{tool}}","tool_use_id":"{{id}}","tool_input":{{input}}}]}""";

    private static async Task<string?> ContextAfterAsync(string home, string payload)
    {
        using var output = new StringWriter();

        await BatchNudge.RunAsync(new StringReader(payload), output, home, TestContext.Current.CancellationToken);

        var text = output.ToString();

        return text.Length is 0 ? null : JsonNode.Parse(text)!["hookSpecificOutput"]!["additionalContext"]!.GetValue<string>();
    }
}
