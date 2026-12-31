using System.Text.Json.Nodes;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace TerseSharp.DashboardTests;

internal sealed record Speaker(string Conversation, string? Agent = null, string? Type = null);

internal sealed class RecordingServer : IAsyncDisposable
{
    private const string CallId = "claudecode/toolUseId";

    private readonly DashboardHome home;
    private readonly McpClient client;

    private int asked;

    private RecordingServer(DashboardHome home, McpClient client)
    {
        this.home = home;
        this.client = client;
    }

    public ValueTask DisposeAsync() => client.DisposeAsync();

    public static async Task<RecordingServer> StartAsync(DashboardHome home)
    {
        await home.EnableAsync();

        return new(home, await McpClient.CreateAsync(
            new StdioClientTransport(new()
            {
                Command = "dotnet",
                Arguments = [DashboardProcess.Assembly, "serve", "--workspace", Path.Join(home.Shop, "Shop.csproj")],
                WorkingDirectory = home.Shop,
                EnvironmentVariables = new Dictionary<string, string?> { ["TERSE_HOME"] = home.Path, ["TERSE_UPDATE"] = "0", ["TERSE_FIRST_NOTICE"] = "0", ["CLAUDE_CONFIG_DIR"] = null },
            }),
            new() { ClientInfo = new() { Name = "dashboard-tests", Version = "1" } },
            cancellationToken: TestContext.Current.CancellationToken));
    }

    public async Task<string> CallAsync(Speaker? speaker, string tool, Dictionary<string, object?> arguments)
    {
        var id = "toolu_" + Interlocked.Increment(ref asked).ToString(CultureInfo.InvariantCulture);
        var result = await client.CallToolAsync(tool, arguments, options: new() { Meta = new JsonObject { [CallId] = id } }, cancellationToken: TestContext.Current.CancellationToken);

        if (speaker is not null)
            await HookAsync("--post-batch", Payload(speaker, "PostToolBatch", new() { ["tool_calls"] = new JsonArray(new JsonObject { ["tool_name"] = "mcp__terse-sharp__" + tool, ["tool_input"] = new JsonObject(), ["tool_use_id"] = id }) }));

        return Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
    }

    public Task CompactAsync(Speaker speaker) => HookAsync("--folder-rules", Payload(speaker, "SessionStart", new() { ["source"] = "compact" }));

    public async Task<IReadOnlyList<CallEvent>> RecordedAsync()
    {
        using var index = new UsageIndex(home.Path);

        return [.. (await index.RefreshedAsync(TestContext.Current.CancellationToken)).Calls.Select(static entry => entry.Call)];
    }

    private async Task HookAsync(string flag, JsonObject payload)
    {
        using var hook = DashboardProcess.Launched(home.Path, ["guard", flag]);

        await hook.StandardInput.WriteAsync(payload.ToJsonString());
        hook.StandardInput.Close();
        await hook.WaitForExitAsync(TestContext.Current.CancellationToken);
    }

    private JsonObject Payload(Speaker speaker, string hookEvent, JsonObject payload)
    {
        payload["hook_event_name"] = hookEvent;
        payload["session_id"] = speaker.Conversation;
        payload["cwd"] = home.Shop;

        if (speaker.Agent is { } agent)
            payload["agent_id"] = agent;

        if (speaker.Type is { } type)
            payload["agent_type"] = type;

        return payload;
    }
}
