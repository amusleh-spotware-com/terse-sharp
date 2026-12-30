using System.Text.Json;
using System.Text.Json.Nodes;

namespace TerseSharp.Server.Dashboard;

internal static class BlockRecorder
{
    private const string Unnamed = "other";

    public static async Task RecordAsync(string home, string payload, GuardVerdict verdict, CancellationToken cancellationToken)
    {
        if (!verdict.Denied || await SettingsFile.ReadAsync(home, cancellationToken).ConfigureAwait(false) is not { Enabled: true } settings)
            return;

        try
        {
            if (await DescribedAsync(payload, verdict, settings.CapturedCharacters, cancellationToken).ConfigureAwait(false) is { } entry)
                await EventLog.KeepAsync(home, entry, EventLog.BlockWriter, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await Console.Error.WriteLineAsync(("terse dashboard event not recorded: " + exception.Message).AsMemory(), cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<BlockEvent?> DescribedAsync(string payload, GuardVerdict verdict, int characters, CancellationToken cancellationToken)
    {
        if (JsonNode.Parse(payload) is not JsonObject root || Text(root, "tool_name") is not { } tool)
            return null;

        var repository = await RepositoryIdentity.FindAsync(Text(root, "cwd") ?? Directory.GetCurrentDirectory(), cancellationToken).ConfigureAwait(false);
        var attempted = Attempted(root["tool_input"] as JsonObject);

        return new(TimeProvider.System.GetUtcNow(), repository, Text(root, "session_id") ?? string.Empty, tool, Replacement(verdict))
        {
            Text = attempted.Length <= characters ? attempted : attempted[..characters],
        };
    }

    internal static string Replacement(GuardVerdict verdict)
    {
        var call = (verdict.Routing ?? verdict.Replaces).AsSpan().TrimStart();
        var end = call.IndexOfAnyWhiteSpace();
        var name = end < 0 ? call : call[..end];

        return name.IsEmpty ? Unnamed : ToolGroups.Named(name.ToString()) ?? Unnamed;
    }

    private static string Attempted(JsonObject? input) => input is null
        ? string.Empty
        : Text(input, "command") ?? Text(input, "file_path") ?? Text(input, "pattern") ?? string.Empty;

    private static string? Text(JsonObject source, string name) =>
        source[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
