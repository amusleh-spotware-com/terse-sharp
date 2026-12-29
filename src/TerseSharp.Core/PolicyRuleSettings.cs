using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TerseSharp.Core;

internal static class PolicyRuleSettings
{
    public static ImmutableArray<KeyValuePair<string, ImmutableArray<string>>> Read(JsonNode? node, PolicyRuleInfo info) =>
        node is JsonObject declared
            ?
            [
                .. info.Settings
                    .Select(name => KeyValuePair.Create(Key(info, name), Values(declared[name])))
                    .Where(static setting => !setting.Value.IsDefault),
            ]
            : [];

    public static bool Reads(JsonObject declared, PolicyRuleInfo? info, string name) =>
        info is not null && info.Settings.Contains(name, StringComparer.Ordinal) && !Values(declared[name]).IsDefault;

    public static string Key(PolicyRuleInfo info, string name) => info.Key + "." + name;

    public static FrozenDictionary<string, ImmutableArray<string>> Merged(
        FrozenDictionary<string, ImmutableArray<string>> held,
        ImmutableArray<KeyValuePair<string, ImmutableArray<string>>> declared)
    {
        if (declared.IsDefaultOrEmpty)
            return held;

        var merged = held.ToDictionary(StringComparer.Ordinal);

        foreach (var (key, values) in declared)
            merged[key] = values;

        return merged.ToFrozenDictionary(StringComparer.Ordinal);
    }

    private static ImmutableArray<string> Values(JsonNode? node) => node?.GetValueKind() switch
    {
        JsonValueKind.String => [node.GetValue<string>()],
        JsonValueKind.True => [bool.TrueString],
        JsonValueKind.False => [bool.FalseString],
        JsonValueKind.Array when node.AsArray().All(static entry => entry?.GetValueKind() is JsonValueKind.String) =>
            [.. node.AsArray().Select(static entry => entry!.GetValue<string>())],
        _ => default,
    };
}
