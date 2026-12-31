using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TerseSharp.Server.Dashboard;

internal static class AgentRecorder
{
    private const string Batch = "PostToolBatch";
    private const string Start = "SessionStart";
    private const string Compaction = "compact";
    private const string ForkedAgent = "fork";

    public static async Task RecordAsync(string home, string payload, CancellationToken cancellationToken)
    {
        try
        {
            if (await SettingsFile.ReadAsync(home, cancellationToken).ConfigureAwait(false) is { Enabled: true } && Described(payload, TimeProvider.System.GetUtcNow()) is { } entry)
                await EventLog.KeepAsync(home, entry, EventLog.BlockWriter, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            await Console.Error.WriteLineAsync(("terse dashboard event not recorded: " + exception.Message).AsMemory(), cancellationToken).ConfigureAwait(false);
        }
    }

    internal static AgentEvent? Described(string payload, DateTimeOffset at) =>
        JsonNode.Parse(payload) is JsonObject root && BatchNudge.Text(root["session_id"]) is { Length: > 0 } session
            ? Described(root, new(at, AgentEvent.Shared, session) { Agent = BatchNudge.Text(root["agent_id"]) ?? string.Empty, Forked = BatchNudge.Text(root["agent_type"]) is ForkedAgent })
            : null;

    private static AgentEvent? Described(JsonObject root, AgentEvent agent) => (BatchNudge.Text(root["hook_event_name"]), BatchNudge.Text(root["source"])) switch
    {
        (Batch, _) when Calls(root) is { IsEmpty: false } calls => agent with { Calls = calls },
        (Start, Compaction) => agent with { Compacted = true },
        _ => null,
    };

    private static ImmutableArray<string> Calls(JsonObject root) => BatchPayload.Calls(root) is { } calls
        ? [.. calls.Where(static call => BatchPayload.Tool(call).Length > 0).Select(static call => BatchNudge.Text(call?["tool_use_id"])).OfType<string>()]
        : [];
}
