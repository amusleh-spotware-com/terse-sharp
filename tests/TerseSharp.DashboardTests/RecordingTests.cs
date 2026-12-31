using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using static TerseSharp.DashboardTests.DashboardSite;

namespace TerseSharp.DashboardTests;

public sealed class RecordingTests(DashboardBrowser browser) : IAsyncDisposable
{
    private const string Source = "namespace Shop;\n\npublic static class Cart\n{\n    public static int Total(int first, int second) => first + second;\n}\n";
    private const string Outline = "get_file_outline";
    private const int MostRuns = 5;

    private readonly DashboardHome home = new();

    public ValueTask DisposeAsync() => home.DisposeAsync();

    [Fact]
    public async Task WhileOff_ARunningServerWritesNothing_AndSwitchedOnItRecordsTheNextCall()
    {
        await PrepareAsync();
        await using var client = await ServedAsync();

        await CallAsync(client, Outline, new() { ["path"] = "Cart.cs" });
        Assert.False(Directory.Exists(DashboardFolder.Root(home.Path)));

        await home.EnableAsync();
        await CallAsync(client, Outline, new() { ["path"] = "Cart.cs" });

        Assert.Equal([Outline], (await RecordedAsync()).Select(static call => call.Tool));
    }

    [Fact]
    public async Task Call_IsRecordedAsItWasSentAndAnswered_WithTheFileItReadBesideIt()
    {
        await PrepareAsync();
        await home.EnableAsync();
        await using var client = await ServedAsync();

        var answer = await CallAsync(client, Outline, new() { ["path"] = "Cart.cs" });

        await CallAsync(client, "get_symbol_source", new() { ["symbolId"] = "Cart.Total" });
        await CallAsync(client, "search_text", new() { ["query"] = "Total" });
        await CallAsync(client, "read_text", new() { ["path"] = "Cart.cs", ["lines"] = "1-2" });

        var calls = await RecordedAsync();

        var file = Assert.Single(calls[0].Files);

        Assert.Equal(new TextSize(Source.Length, TextSize.Of(Source).Tokens + 7 + 1), file.Size);
        Assert.Equal([1, 1, 0, 1], calls.Select(static call => call.Files.Length));
        Assert.All([calls[1], calls[3]], call => Assert.Equal((file.Key, file.Size), (call.Files[0].Key, call.Files[0].Size)));
        Assert.Equal((0L, 0L, calls[3].OutputTokens ?? 0), (file.ReturnedTokens, calls[1].Files[0].ReturnedTokens, calls[3].Files[0].ReturnedTokens));
        Assert.Equal([false, false, false, true], calls.Select(static call => call.Partial));
        Assert.All(calls, static call => Assert.Null(call.BaselineTokens));
        Assert.Equal(answer.Length, calls[0].OutputCharacters);
        Assert.All(calls, static call => Assert.Equal((TextSize.Of(call.Arguments).Tokens, TextSize.Of(call.Answer).Tokens), (call.InputTokens, call.OutputTokens)));
        Assert.Equal(calls[0].Arguments.Length, calls[0].InputCharacters);
        Assert.Equal("{\"path\":\"Cart.cs\"}", calls[0].Arguments);
        Assert.Equal(answer, calls[0].Answer);
        Assert.All(calls, call => Assert.Equal((home.Shop, "dashboard-tests", "ok"), (call.Repository, call.Client, call.Outcome)));
        Assert.Single(calls.Select(static call => call.Session).Distinct(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("build")]
    [InlineData("get_diagnostics")]
    public async Task RepeatedRun_IsRecordedWithTheTimeOfTheRunItAnsweredFrom(string tool)
    {
        await PrepareAsync();
        await home.EnableAsync();
        await using var client = await ServedAsync();

        await CallAsync(client, "build", []);

        for (var attempt = 0; attempt < MostRuns && !(await CallAsync(client, tool, [])).Contains("UNCHANGED", StringComparison.Ordinal);)
            attempt++;

        var calls = await RecordedAsync();

        Assert.Contains("UNCHANGED", calls[^1].Answer, StringComparison.Ordinal);
        Assert.Null(calls[^2].RepeatedRunMilliseconds);
        Assert.InRange(calls[^1].RepeatedRunMilliseconds ?? -1, 1, calls[^2].Milliseconds);
    }

    [Fact]
    public async Task Input_IsCountedAsItWasSent()
    {
        await PrepareAsync();
        await home.EnableAsync();
        await using var client = await ServedAsync();

        await CallAsync(client, "search_text", new() { ["query"] = "List<int> a = 'q' + \u00e9 && b;" });

        var call = Assert.Single(await RecordedAsync());

        Assert.Equal("{\"query\":\"List<int> a = 'q' + \u00e9 && b;\"}", call.Arguments);
        Assert.Equal(call.Arguments.Length, call.InputCharacters);
    }

    [Fact]
    public async Task Input_WithNamesTheServerTranslates_IsStillCountedAsItWasSent()
    {
        await PrepareAsync();
        await home.EnableAsync();
        await using var client = await ServedAsync();

        await CallAsync(client, "read_text", new() { ["path"] = "Cart.cs", ["offset"] = 1, ["limit"] = 2 });

        var call = Assert.Single(await RecordedAsync());

        Assert.Equal(("ok", "{\"path\":\"Cart.cs\",\"offset\":1,\"limit\":2}"), (call.Outcome, call.Arguments));
        Assert.Equal(call.Arguments.Length, call.InputCharacters);
    }

    [Fact]
    public async Task Guard_RecordsWhatItRefusedOrTookOut_ButNotWhatItOnlyCommentedOn()
    {
        await PrepareAsync();
        await home.EnableAsync();

        foreach (var command in (string[])["dotnet build", "dotnet build; npm ci", "sleep 100", "npm ci && cat Cart.cs && npm test", "git log -1; git commit -m x", "npm ci"])
            await BlockedAsync(home, command);

        using var index = new UsageIndex(home.Path);
        var blocks = (await index.RefreshedAsync(TestContext.Current.CancellationToken)).Blocks;

        Assert.Equal([("dotnet build", "build"), ("dotnet build; npm ci", "build"), ("sleep 100", "other")], blocks.Select(static block => (block.Text, block.Replacement)));
        Assert.All(blocks, block => Assert.Equal((home.Shop, "Bash"), (block.Repository, block.Tool)));
    }

    [Fact]
    public async Task Build_IsMeasuredAgainstOneCommand_NotAgainstTheProbesBesideIt()
    {
        await PrepareAsync();
        await home.EnableAsync();
        await using var client = await ServedAsync();

        await CallAsync(client, "build", []);
        await File.WriteAllTextAsync(Path.Join(home.Shop, "Cart.cs"), "class Broken {", TestContext.Current.CancellationToken);
        await CallAsync(client, "build", new() { ["force"] = true });

        var calls = await RecordedAsync();

        Assert.All(calls, static call => Assert.InRange(call.BaselineCharacters ?? 0, 150, BuiltInShell.MostOfAFailure));
        Assert.All(calls, static call => Assert.InRange((double)(call.BaselineCharacters ?? 0) / (call.BaselineTokens ?? 1), 1.5, 5));
    }

    [Fact]
    public async Task DryRun_IsNoPolicyFinding_BecauseNothingLanded()
    {
        await PrepareAsync();
        await home.EnableAsync();
        await using var client = await ServedAsync();
        var edit = new Dictionary<string, object?> { ["typeSymbolId"] = "Cart", ["declaration"] = "// adds one\npublic static int Next(int value) => value + 1;" };

        await CallAsync(client, "add_member", new(edit) { ["dryRun"] = true });
        await CallAsync(client, "add_member", edit);

        Assert.Equal([0, 1], (await RecordedAsync()).Select(static call => call.Findings.Length));
    }

    [Fact]
    public async Task UnreadableFolder_NeverBreaksAToolCall()
    {
        await PrepareAsync();
        await home.EnableAsync();
        using var closed = new ClosedFolder(DashboardFolder.Root(home.Path));
        await using var client = await ServedAsync();

        Assert.Contains("Cart", await CallAsync(client, Outline, new() { ["path"] = "Cart.cs" }), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CapturedText_StopsAtTheLimit_AndTheCountsStayWhole()
    {
        await PrepareAsync();
        await SettingsFile.WriteAsync(home.Path, DashboardSettings.Default with { Enabled = true, CapturedCharacters = 5 }, TestContext.Current.CancellationToken);
        await using var client = await ServedAsync();

        await CallAsync(client, Outline, new() { ["path"] = "Cart.cs" });

        var call = Assert.Single(await RecordedAsync());

        Assert.Equal("{\"pat", call.Arguments);
        Assert.Equal(5, call.Answer.Length);
        Assert.True(call.OutputCharacters > 5);
    }

    [Fact]
    public async Task RealSession_WithAMeasuredBuildABrokenEditAPolicyRejectionAndABlockedTool_AppearsOnTheOpenPage()
    {
        await using var site = await StartAsync(browser, static _ => Task.CompletedTask);

        await PrepareAsync(site.Home);
        await File.WriteAllTextAsync(Path.Join(site.Home.Shop, ".terse.json"), """{ "policy": { "rules": { "comments": "reject" } } }""", TestContext.Current.CancellationToken);
        await site.OpenAsync("protection");
        await Expect(site.Tile("tile-broken")).ToHaveTextAsync("0");

        await using var client = await ServedAsync(site.Home);

        await CallAsync(client, "replace_symbol_body", new() { ["symbolId"] = "Cart.Total", ["body"] = "=> Missing()" });
        await CallAsync(client, "add_member", new() { ["typeSymbolId"] = "Cart", ["declaration"] = "// adds one\npublic static int Next(int value) => value + 1;" });
        await CallAsync(client, "build", []);
        await BlockedAsync(site.Home, "dotnet build");

        await Expect(site.Tile("tile-broken")).ToHaveTextAsync("1");
        await Expect(site.Tile("tile-rejected")).ToHaveTextAsync("1");
        await Expect(site.Tile("tile-blocked")).ToHaveTextAsync("1");
        await Expect(site.Find("finding")).ToContainTextAsync("comments");
        await Expect(site.Find("finding")).ToContainTextAsync("Rejected");
        await Expect(site.Find("block")).ToContainTextAsync("dotnet build");

        await site.Find("nav-sessions").ClickAsync();
        await Expect(site.Find("session")).ToContainTextAsync("Running");
        await site.Find("nav-calls").ClickAsync();
        await site.Find("call").First.ClickAsync();
        await Expect(site.Find("baseline")).ToContainTextAsync("saved");
    }

    private Task PrepareAsync() => PrepareAsync(home);

    private static async Task PrepareAsync(DashboardHome home)
    {
        await File.WriteAllTextAsync(Path.Join(home.Shop, "Cart.cs"), Source, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Join(home.Shop, "Shop.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>", TestContext.Current.CancellationToken);
    }

    private Task<McpClient> ServedAsync() => ServedAsync(home);

    private static Task<McpClient> ServedAsync(DashboardHome home) => McpClient.CreateAsync(
        new StdioClientTransport(new()
        {
            Command = "dotnet",
            Arguments = [DashboardProcess.Assembly, "serve", "--workspace", Path.Join(home.Shop, "Shop.csproj")],
            WorkingDirectory = home.Shop,
            EnvironmentVariables = new Dictionary<string, string?> { ["TERSE_HOME"] = home.Path, ["TERSE_UPDATE"] = "0", ["TERSE_FIRST_NOTICE"] = "0", ["CLAUDE_CONFIG_DIR"] = null },
        }),
        new() { ClientInfo = new() { Name = "dashboard-tests", Version = "1" } },
        cancellationToken: TestContext.Current.CancellationToken);

    private static async Task<string> CallAsync(McpClient client, string tool, Dictionary<string, object?> arguments)
    {
        var result = await client.CallToolAsync(tool, arguments, cancellationToken: TestContext.Current.CancellationToken);

        return Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
    }

    private static async Task BlockedAsync(DashboardHome home, string command)
    {
        using var guard = DashboardProcess.Launched(home.Path, ["guard"]);

        await guard.StandardInput.WriteAsync(JsonSerializer.Serialize(new { tool_name = "Bash", session_id = "abc", cwd = home.Shop, tool_input = new { command } }));
        guard.StandardInput.Close();
        await guard.WaitForExitAsync(TestContext.Current.CancellationToken);
    }

    private async Task<IReadOnlyList<CallEvent>> RecordedAsync()
    {
        using var index = new UsageIndex(home.Path);
        var snapshot = await index.RefreshedAsync(TestContext.Current.CancellationToken);
        var calls = await Task.WhenAll(snapshot.Calls.Select(static entry => UsageIndex.WholeAsync(entry.Line, TestContext.Current.CancellationToken)));

        return [.. calls.OfType<CallEvent>()];
    }
}
