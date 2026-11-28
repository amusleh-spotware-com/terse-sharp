using System.Buffers;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TerseSharp.Server;

public static class BatchNudge
{
    internal const string Nudge =
        "That response carried ONE read-only terse call. Before the next one, list everything you still need, and request every item that does not depend on another's result in ONE response - independent calls in one message run concurrently, and each call sent alone pays a full model round trip.";

    internal const string Unidentified = "-";

    private static readonly string[] BatchKeys = ["tool_calls", "tool_uses", "tools", "batch", "calls"];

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

        var plural = Root(payload) is { } root ? await BatchRun.PluralAsync(home, root, cancellationToken).ConfigureAwait(false) : null;
        var verdict = Classify(payload);

        if (verdict is { } eligible)
            await NudgeHoldOut.RecordAsync(home, eligible, cancellationToken).ConfigureAwait(false);

        if (BatchContext.Combined(plural, Decide(verdict)) is { } context)
            await output.WriteLineAsync(context.AsMemory(), cancellationToken).ConfigureAwait(false);

        return 0;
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

    internal static JsonObject? Single(JsonObject root)
    {
        foreach (var key in BatchKeys)
        {
            if (root[key] is JsonArray calls)
                return calls.Count is 1 ? calls[0] as JsonObject : null;
        }

        return null;
    }

    private static bool IsTerseRead(ReadOnlySpan<char> name)
    {
        if (!name.StartsWith("mcp__", StringComparison.Ordinal))
            return false;

        var qualified = name[5..];
        var split = qualified.LastIndexOf("__", StringComparison.Ordinal);

        return split > 0
            && qualified[..split].Contains("terse", StringComparison.OrdinalIgnoreCase)
            && ReadTools.GetAlternateLookup<ReadOnlySpan<char>>().Contains(qualified[(split + 2)..]);
    }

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
