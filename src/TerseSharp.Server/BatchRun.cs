using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;

namespace TerseSharp.Server;

internal static class BatchRun
{
    internal const string DirectoryName = "batch-run";
    internal const string LogFileName = "batch-plural.log";

    internal static async Task<string?> PluralAsync(string home, JsonObject root, CancellationToken cancellationToken)
    {
        if (BatchNudge.Usable(BatchNudge.Text(root["session_id"])) is not { } session)
            return null;

        var call = BatchNudge.Single(root);
        var steer = await FollowAsync(home, session, BatchNudge.Text(call?["tool_name"] ?? call?["name"]), (call?["tool_input"] ?? call?["input"]) as JsonObject, cancellationToken).ConfigureAwait(false);

        if (steer is null)
            return null;

        var verdict = new BatchVerdict(session, BatchNudge.Usable(BatchNudge.Text(call?["tool_use_id"] ?? call?["id"])) ?? BatchNudge.Unidentified, NudgeHoldOut.Assign(session));
        await NudgeHoldOut.RecordAsync(home, verdict, LogFileName, cancellationToken).ConfigureAwait(false);

        return verdict.Arm is NudgeArm.Nudged ? steer : null;
    }

    private static async Task<string?> FollowAsync(string home, string session, string? tool, JsonObject? input, CancellationToken cancellationToken)
    {
        var folder = Path.Join(home, ".terse", DirectoryName);
        var path = Path.Join(folder, FolderRuleLedger.FileName(session));
        var previous = await BatchRunStore.ReadAsync(path, cancellationToken).ConfigureAwait(false);
        var next = Advanced(previous, Called(tool, input));

        await BatchRunStore.StoreAsync(folder, path, next, cancellationToken).ConfigureAwait(false);

        return next is { Count: RepeatSteer.Threshold } now && previous is { } before ? Replayed(before, now) : null;
    }

    private static RunCall? Called(string? name, JsonObject? input) =>
        Short(name) is { } tool && input is not null && Batchable(new CallToolRequestParams { Name = tool, Arguments = Arguments(input) }) is { } parameters
            ? new RunCall(tool, RepeatSteer.Argument(parameters, tool) ?? string.Empty, RepeatSteer.Mode(parameters), 1)
            : null;

    private static CallToolRequestParams? Batchable(CallToolRequestParams parameters) =>
        RepeatSteer.Batched(parameters, parameters.Name) || RepeatSteer.Unbatchable(parameters, parameters.Name) ? null : parameters;

    private static Dictionary<string, JsonElement> Arguments(JsonObject input)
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
        string.Equals(before.Tool, now.Tool, StringComparison.Ordinal) && string.Equals(before.Mode, now.Mode, StringComparison.Ordinal);

    private static string? Replayed(RunCall before, RunCall now)
    {
        RepeatSteer.Forget();
        _ = RepeatSteer.Steer(before.Tool, value: Valued(before.Value), mode: before.Mode);

        return RepeatSteer.Steer(now.Tool, value: Valued(now.Value), mode: now.Mode);
    }

    private static string? Valued(string value) => value.Length > 0 ? value : null;
}

internal static class BatchContext
{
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

internal readonly record struct RunCall(string Tool, string Value, string Mode, int Count);
