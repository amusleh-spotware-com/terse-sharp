using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TerseSharp.Core;

internal static class PolicyKeys
{
    private static readonly string[] Ordered =
        ["enabled", "action", "allowOverride", "cognitiveThreshold", "groups", "rules", "analyzers", "bans", "meaninglessSuffixes", "naming", "overrides"];

    private static readonly FrozenSet<string> Known = Ordered.ToFrozenSet(StringComparer.Ordinal);

    public static bool Contains(string key) => Known.Contains(key);

    public static IReadOnlyList<string> Order() => Ordered;
}

internal static class PolicyOverrideSettings
{
    private static readonly FrozenSet<string> EntryKeys = new[] { "paths", "rules" }.ToFrozenSet(StringComparer.Ordinal);

    public static PolicyOptions With(PolicyOptions options, JsonObject policy, ImmutableArray<string>.Builder ignored)
    {
        if (policy["overrides"] is not { } declared)
            return options;

        if (options.OverridesBarred)
            return Skipped(options, "overrides (allowOverride=false in your home .terse.json)", ignored);

        return declared is JsonArray entries
            ? options with { Overrides = [.. Parsed(entries, ignored)] }
            : Skipped(options, "overrides", ignored);
    }

    private static List<PolicyOverride> Parsed(JsonArray entries, ImmutableArray<string>.Builder ignored)
    {
        var parsed = new List<PolicyOverride>(entries.Count);

        for (var index = 0; index < entries.Count; index++)
        {
            if (Entry(entries[index], string.Create(CultureInfo.InvariantCulture, $"overrides[{index}]"), ignored) is { } entry)
                parsed.Add(entry);
        }

        return parsed;
    }

    private static PolicyOverride? Entry(JsonNode? node, string label, ImmutableArray<string>.Builder ignored)
    {
        if (node is not JsonObject entry)
            return Skipped(label, ignored);

        ignored.AddRange(entry.Select(pair => pair.Key).Where(key => !EntryKeys.Contains(key)).Select(key => label + "." + key));

        var paths = Paths(entry["paths"]);
        var rules = Rules(entry["rules"], label, ignored);

        return (paths.IsEmpty, rules.IsEmpty) switch
        {
            (true, _) => Skipped(label + ".paths", ignored),
            (_, true) => Skipped(label + ".rules", ignored),
            _ => new PolicyOverride(paths, rules),
        };
    }

    private static ImmutableArray<string> Paths(JsonNode? node) =>
        node is JsonArray entries && entries.All(Usable)
            ? [.. entries.Select(entry => entry!.GetValue<string>())]
            : [];

    private static bool Usable(JsonNode? entry) =>
        entry?.GetValueKind() is JsonValueKind.String && PolicyOverride.IsUsablePath(entry.GetValue<string>());

    private static ImmutableArray<PolicyRuleDelta> Rules(JsonNode? node, string label, ImmutableArray<string>.Builder ignored)
    {
        if (node is not JsonObject entries)
            return [];

        var deltas = ImmutableArray.CreateBuilder<PolicyRuleDelta>(entries.Count);

        foreach (var entry in entries)
        {
            var key = label + ".rules." + entry.Key;
            var info = PolicyRules.ByKey(entry.Key);

            if (info is not null && PolicySettings.Delta(entry.Value, info) is { } delta)
                deltas.Add(delta);
            else
                ignored.Add(key);

            ignored.AddRange(PolicySettings.Unrecognised(entry.Value, info).Select(part => key + "." + part));
        }

        return deltas.ToImmutable();
    }

    private static PolicyOptions Skipped(PolicyOptions options, string label, ImmutableArray<string>.Builder ignored)
    {
        ignored.Add(label);

        return options;
    }

    private static PolicyOverride? Skipped(string label, ImmutableArray<string>.Builder ignored)
    {
        ignored.Add(label);

        return null;
    }
}
