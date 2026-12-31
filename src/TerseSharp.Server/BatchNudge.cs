using System.Buffers;
using System.Text.Json;
using System.Text.Json.Nodes;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.Server;

public static class BatchNudge
{
    internal const string Nudge =
        "Two responses in a row each carried ONE read-only terse call, and the second did not use what the first answered. Send independent calls in ONE response: they run concurrently, and each one sent alone pays a full model round trip.";

    internal const string Unidentified = "-";

    private static readonly SearchValues<char> Blanks = SearchValues.Create(" \t\r\n");

    private static readonly HashSet<string> ReadTools =
    [
        with(StringComparer.Ordinal),
        "changed_files", "diff_symbols", "diff_text", "find_files", "find_implementations", "find_registrations",
        "find_usages", "get_diagnostics", "get_file_outline", "get_symbol", "get_symbol_source", "get_type_outline",
        "history", "list_endpoints", "list_projects", "list_workspaces", "package_list", "project_properties",
        "read_text", "search_regex", "search_symbols", "search_text", "solution_projects", "workspace_status",
        "resx_files", "resx_find", "resx_get", "resx_usages",
        "xaml_bindings", "xaml_codebehind", "xaml_find", "xaml_localization", "xaml_names", "xaml_outline",
        "xaml_resolve", "xaml_resources", "xaml_styles",
        "razor_bindings", "razor_codebehind", "razor_component", "razor_find", "razor_outline",
    ];

    private static readonly string Injected = BatchContext.Wrapped(Nudge);

    internal static IReadOnlyCollection<string> Reads => ReadTools;

    public static Task<int> RunAsync(TextReader input, TextWriter output, CancellationToken cancellationToken) =>
        RunAsync(input, output, ClientRegistrar.Home(), cancellationToken);

    internal static async Task<int> RunAsync(TextReader input, TextWriter output, string home, CancellationToken cancellationToken)
    {
        var payload = await input.ReadToEndAsync(cancellationToken).ConfigureAwait(false);

        FolderRules.Settle(payload, home);
        await AgentRecorder.RecordAsync(home, payload, cancellationToken).ConfigureAwait(false);

        var root = Root(payload);
        var steer = root is null ? null : await BatchContext.SteerAsync(home, root, cancellationToken).ConfigureAwait(false);
        var verdict = await DueAsync(payload, root, home, cancellationToken).ConfigureAwait(false);

        if (verdict is { } eligible)
            await NudgeHoldOut.RecordAsync(home, eligible, cancellationToken).ConfigureAwait(false);

        if (BatchContext.Combined(steer, Decide(verdict)) is { } context)
            await output.WriteLineAsync(context.AsMemory(), cancellationToken).ConfigureAwait(false);

        return 0;
    }

    private static async Task<BatchVerdict?> DueAsync(string payload, JsonObject? root, string home, CancellationToken cancellationToken)
    {
        var verdict = Classify(payload);

        return root is not null && await ReadPair.DueAsync(home, root, verdict is not null, cancellationToken).ConfigureAwait(false) ? verdict : null;
    }

    internal static string? Decide(BatchVerdict? verdict) => verdict is { Arm: NudgeArm.Nudged } ? Injected : null;

    internal static BatchVerdict? Classify(string payload)
    {
        try
        {
            return JsonNode.Parse(payload) is JsonObject root && Eligible(root) is { } call && Usable(Text(root["session_id"])) is { } session
                ? new BatchVerdict(session, Usable(Text(call["tool_use_id"] ?? call["id"])) ?? Unidentified, NudgeHoldOut.Assign(session))
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static string? Usable(string? id) => id is { Length: > 0 } && !id.AsSpan().ContainsAny(Blanks) ? id : null;

    internal static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    private static JsonObject? Eligible(JsonObject root) =>
        Single(root) is { } call && Text(call["tool_name"] ?? call["name"]) is { } name && IsTerseRead(name) ? call : null;

    internal static JsonObject? Single(JsonObject root) => BatchPayload.Calls(root) is { Count: 1 } calls ? calls[0] as JsonObject : null;

    private static bool IsTerseRead(ReadOnlySpan<char> name) =>
        ReadTools.GetAlternateLookup<ReadOnlySpan<char>>().Contains(BatchPayload.Tool(name));

    private static JsonObject? Root(string payload)
    {
        try
        {
            return JsonNode.Parse(payload) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
