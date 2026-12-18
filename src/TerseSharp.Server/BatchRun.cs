using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;

namespace TerseSharp.Server;

internal static class BatchRun
{
    internal const string DirectoryName = "batch-run";
    internal const string LogFileName = "batch-plural.log";
    internal const string ShellTool = "Bash";
    internal const string ShellNudge =
        "Two Bash calls in a row, each sent alone. Send independent shell commands in ONE message as parallel Bash calls, or chain them with ; in one command - each call sent alone pays a full model round trip.";

    internal static async Task<string?> PluralAsync(string home, JsonObject root, CancellationToken cancellationToken)
    {
        if (BatchNudge.Usable(BatchNudge.Text(root["session_id"])) is not { } session)
            return null;

        var call = BatchNudge.Single(root);
        var steer = await FollowAsync(home, session, call, cancellationToken).ConfigureAwait(false);

        if (steer is null)
            return null;

        var verdict = new BatchVerdict(session, BatchNudge.Usable(BatchNudge.Text(call?["tool_use_id"] ?? call?["id"])) ?? BatchNudge.Unidentified, NudgeHoldOut.Assign(session));
        await NudgeHoldOut.RecordAsync(home, verdict, LogFileName, cancellationToken).ConfigureAwait(false);

        return verdict.Arm is NudgeArm.Nudged ? steer : null;
    }

    private static async Task<string?> FollowAsync(string home, string session, JsonObject? call, CancellationToken cancellationToken)
    {
        var tool = BatchNudge.Text(call?["tool_name"] ?? call?["name"]);
        var input = (call?["tool_input"] ?? call?["input"]) as JsonObject;
        var folder = Path.Join(home, ".terse", DirectoryName);
        var path = Path.Join(folder, FolderRuleLedger.FileName(session));
        var previous = await BatchRunStore.ReadAsync(path, cancellationToken).ConfigureAwait(false);
        var next = Advanced(previous, Called(tool, input, call?["tool_response"] ?? call?["output"]));

        await BatchRunStore.StoreAsync(folder, path, next, cancellationToken).ConfigureAwait(false);

        return (next, previous) switch
        {
            ({ Count: RepeatSteer.Threshold, Tool: ShellTool }, not null) => ShellNudge,
            ({ Count: RepeatSteer.Threshold } now, { } before) => Replayed(before, now),
            _ => null,
        };
    }

    private static RunCall? Called(string? name, JsonObject? input, JsonNode? response) => name switch
    {
        ShellTool => ShellRun.Called(input, response),
        _ => Short(name) is { } tool && input is not null && Batchable(new CallToolRequestParams { Name = tool, Arguments = Arguments(input) }) is { } parameters
            ? new RunCall(tool, RepeatSteer.Argument(parameters, tool) ?? string.Empty, RepeatSteer.Mode(parameters), 1)
            : null,
    };

    private static CallToolRequestParams? Batchable(CallToolRequestParams parameters) =>
        RepeatSteer.Batched(parameters, parameters.Name) || RepeatSteer.Unbatchable(parameters, parameters.Name) ? null : parameters;

    internal static Dictionary<string, JsonElement> Arguments(JsonObject input)
    {
        Dictionary<string, JsonElement> arguments = new(input.Count, StringComparer.Ordinal);

        foreach (var property in JsonElement.Parse(input.ToJsonString()).EnumerateObject())
            arguments[property.Name] = property.Value;

        return arguments;
    }

    private static string? Short(string? name)
    {
        if (name is null || !name.StartsWith("mcp__", StringComparison.Ordinal))
            return null;

        var qualified = name.AsSpan(5);
        var split = qualified.LastIndexOf("__", StringComparison.Ordinal);

        if (split <= 0 || !qualified[..split].Contains("terse", StringComparison.OrdinalIgnoreCase))
            return null;

        var tool = new string(qualified[(split + 2)..]);

        return RepeatSteer.Plural.ContainsKey(tool) ? tool : null;
    }

    private static RunCall? Advanced(RunCall? previous, RunCall? current) => (previous, current) switch
    {
        (_, null) => null,
        ({ } before, { } now) when Continues(before, now) => now with { Count = before.Count + 1 },
        _ => current,
    };

    private static bool Continues(RunCall before, RunCall now) =>
        SameKind(before, now) && !(now.Tool is ShellTool && ShellRun.Follows(before, now));

    private static string? Replayed(RunCall before, RunCall now)
    {
        RepeatSteer.Forget();
        _ = RepeatSteer.Steer(before.Tool, value: Valued(before.Value), mode: before.Mode);

        return RepeatSteer.Steer(now.Tool, value: Valued(now.Value), mode: now.Mode);
    }

    private static string? Valued(string value) => value.Length > 0 ? value : null;

    private static bool SameKind(RunCall before, RunCall now) =>
        string.Equals(before.Tool, now.Tool, StringComparison.Ordinal) && string.Equals(before.Mode, now.Mode, StringComparison.Ordinal);
}

internal static class BatchContext
{
    internal static async Task<string?> SteerAsync(string home, JsonObject root, CancellationToken cancellationToken)
    {
        var pair = await EditRunPair.SteerAsync(home, root, cancellationToken).ConfigureAwait(false);

        return await BatchRun.PluralAsync(home, root, cancellationToken).ConfigureAwait(false) ?? pair;
    }

    internal static string? Combined(string? plural, string? nudge) => (plural, nudge) switch
    {
        (null, _) => nudge,
        ({ } steer, null) => Wrapped(steer),
        ({ } steer, _) => Wrapped(string.Concat(steer, "\n", BatchNudge.Nudge)),
    };

    internal static string Wrapped(string text) => new JsonObject
    {
        ["hookSpecificOutput"] = new JsonObject
        {
            ["hookEventName"] = "PostToolBatch",
            ["additionalContext"] = text,
        },
    }.ToJsonString();
}

internal readonly record struct RunCall(string Tool, string Value, string Mode, int Count, string Answer = "");

internal static class BatchPayload
{
    private static readonly string[] BatchKeys = ["tool_calls", "tool_uses", "tools", "batch", "calls"];

    internal static JsonArray? Calls(JsonObject root)
    {
        foreach (var key in BatchKeys)
        {
            if (root[key] is JsonArray calls)
                return calls;
        }

        return null;
    }

    internal static string Tool(JsonNode? call) =>
        call is JsonObject known && BatchNudge.Text(known["tool_name"] ?? known["name"]) is { } name ? new string(Tool(name.AsSpan())) : string.Empty;

    internal static ReadOnlySpan<char> Tool(ReadOnlySpan<char> name)
    {
        if (!name.StartsWith("mcp__", StringComparison.Ordinal))
            return [];

        var qualified = name[5..];
        var split = qualified.LastIndexOf("__", StringComparison.Ordinal);

        return split > 0 && qualified[..split].Contains("terse", StringComparison.OrdinalIgnoreCase) ? qualified[(split + 2)..] : [];
    }

    internal static string Input(JsonNode? call) =>
        call is JsonObject known && (known["tool_input"] ?? known["input"]) is { } input ? input.ToJsonString() : string.Empty;
}

internal static class EditRunPair
{
    internal const string Nudge =
        "That run checked an edit sent one message earlier. Next time send the .cs edit and its run_tests or build in ONE message, edit first: they run in order, and the second message costs a full model round trip.";

    private const string DirectoryName = "batch-edit";
    private const string LogFileName = "batch-edit-run.log";

    private static readonly HashSet<string> SymbolEdits =
    [
        with(StringComparer.Ordinal),
        "add_member", "change_signature", "delete_symbol", "extract_interface", "move_type_to_file",
        "move_type_to_namespace", "rename_symbol", "replace_symbol", "replace_symbol_body",
    ];

    private static readonly HashSet<string> TextEdits = [with(StringComparer.Ordinal), "edit_text", "write_text"];
    private static readonly HashSet<string> Runs = [with(StringComparer.Ordinal), "build", "run_tests"];
    private static readonly RunCall EditsOnly = new("edits", string.Empty, string.Empty, 1);

    internal static IReadOnlyCollection<string> Ordered { get; } = [.. SymbolEdits, .. TextEdits, .. Runs];

    internal static async Task<string?> SteerAsync(string home, JsonObject root, CancellationToken cancellationToken)
    {
        if (BatchNudge.Usable(BatchNudge.Text(root["session_id"])) is not { } session || BatchPayload.Calls(root) is not { Count: > 0 } calls)
            return null;

        if (!await FollowsEditsAsync(home, session, calls, cancellationToken).ConfigureAwait(false) || !calls.All(IsRun))
            return null;

        var verdict = new BatchVerdict(session, Identified(calls[^1]), NudgeHoldOut.Assign(session));
        await NudgeHoldOut.RecordAsync(home, verdict, LogFileName, cancellationToken).ConfigureAwait(false);

        return verdict.Arm is NudgeArm.Nudged ? Nudge : null;
    }

    private static async Task<bool> FollowsEditsAsync(string home, string session, JsonArray calls, CancellationToken cancellationToken)
    {
        var folder = Path.Join(home, ".terse", DirectoryName);
        var path = Path.Join(folder, FolderRuleLedger.FileName(session));
        var previous = await BatchRunStore.ReadAsync(path, cancellationToken).ConfigureAwait(false);

        await BatchRunStore.StoreAsync(folder, path, calls.All(IsEdit) ? EditsOnly : null, cancellationToken).ConfigureAwait(false);

        return previous is not null;
    }

    private static bool IsRun(JsonNode? call) => Runs.Contains(BatchPayload.Tool(call));

    private static bool IsEdit(JsonNode? call)
    {
        var input = BatchPayload.Input(call);

        return !input.Contains("\"dryRun\":true", StringComparison.Ordinal) && WritesCode(BatchPayload.Tool(call), input);
    }

    private static bool WritesCode(string tool, string input) =>
        SymbolEdits.Contains(tool) || (TextEdits.Contains(tool) && input.Contains(".cs\"", StringComparison.OrdinalIgnoreCase));

    private static string Identified(JsonNode? call) =>
        BatchNudge.Usable(BatchNudge.Text(call?["tool_use_id"] ?? call?["id"])) ?? BatchNudge.Unidentified;
}
