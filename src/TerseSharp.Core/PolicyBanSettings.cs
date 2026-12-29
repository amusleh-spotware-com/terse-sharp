using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TerseSharp.Core;

internal sealed record BanSwitches(string Key, FrozenSet<string> Names, FrozenDictionary<string, PolicyAction> Held);

internal static class PolicyBanSettings
{
    private const string Section = "bans";

    private static readonly FrozenSet<string> Keys = new[] { "apis", "file", "presets", "constructs", "text", "paths" }.ToFrozenSet(StringComparer.Ordinal);

    internal static readonly FrozenSet<string> Constructs = new[]
    {
        "region", "dynamic", "goto", "unsafe", "finalizer", "publicField", "staticMutableField", "publicSetter",
        "outParameter", "optionalParameter", "boolParameter", "tupleReturn", "multipleTypesPerFile", "memberHiding",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    public static PolicyOptions With(PolicyOptions options, JsonObject policy, ImmutableArray<string>.Builder ignored)
    {
        if (policy[Section] is not { } declared)
            return options;

        if (declared is not JsonObject bans)
        {
            ignored.Add(Section);

            return options;
        }

        ignored.AddRange(bans.Select(static entry => entry.Key).Where(static key => !Keys.Contains(key)).Select(static key => Section + "." + key));

        var held = Read(bans, options.Bans, ignored) with { IsRuled = Rules(policy, PolicyRule.BannedApis) };

        return Raised(options with { Bans = held }, policy, Read(bans, PolicyBanList.None, ImmutableArray.CreateBuilder<string>()));
    }

    public static PolicyOptions Raised(PolicyOptions options, PolicyRule rule, PolicyAction strongest)
    {
        if (strongest is PolicyAction.Off)
            return options;

        var held = options.Limit(rule).Action;

        return new PolicyRuleDelta(rule, strongest > held ? strongest : held, null).Applied(options);
    }

    public static JsonObject Entries(JsonObject bans, string key, ImmutableArray<string>.Builder ignored)
    {
        if (bans[key] is JsonObject entries)
            return entries;

        if (bans[key] is not null)
            ignored.Add(Section + "." + key);

        return [];
    }

    private static PolicyBanList Read(JsonObject bans, PolicyBanList held, ImmutableArray<string>.Builder ignored)
    {
        var own = PolicyBanEntries.Apis(bans, ignored);

        return new PolicyBanList(
            PolicyBanList.Merged(held.Apis.Concat(own)),
            Switched(bans, new BanSwitches("presets", PolicyBanPresets.Names, held.Presets), ignored),
            Switched(bans, new BanSwitches("constructs", Constructs, held.Constructs), ignored))
        {
            File = FileOf(bans, ignored),
            Own = own,
            Files = held.Files,
            Texts = PolicyBanList.Merged(held.Texts.Concat(PolicyBanEntries.Texts(bans, ignored))),
            Paths = PolicyBanList.Merged(held.Paths.Concat(PolicyBanEntries.Paths(bans, ignored))),
        };
    }

    private static FrozenDictionary<string, PolicyAction> Switched(JsonObject bans, BanSwitches switches, ImmutableArray<string>.Builder ignored)
    {
        var actions = switches.Held.ToDictionary(StringComparer.Ordinal);

        foreach (var (key, value) in Switches(bans, switches.Key, ignored))
        {
            if (switches.Names.TryGetValue(key, out var name) && PolicyBanEntries.ActionOf(value) is { } action)
                actions[name] = action;
            else
                ignored.Add(Section + "." + switches.Key + "." + key);
        }

        return actions.ToFrozenDictionary(StringComparer.Ordinal);
    }

    private static string? FileOf(JsonObject bans, ImmutableArray<string>.Builder ignored)
    {
        if (bans["file"] is not { } declared)
            return null;

        if (declared.GetValueKind() is JsonValueKind.String && declared.GetValue<string>() is { Length: > 0 } file)
            return file;

        ignored.Add(PolicyBanFile.Origin);

        return null;
    }

    private static IEnumerable<KeyValuePair<string, JsonNode?>> Switches(JsonObject bans, string key, ImmutableArray<string>.Builder ignored) => bans[key] is JsonArray names
        ? names.Select(static name => KeyValuePair.Create(name?.ToString() ?? "null", (JsonNode?)JsonValue.Create(true)))
        : Entries(bans, key, ignored);

    private static PolicyOptions Raised(PolicyOptions options, JsonObject policy, PolicyBanList added)
    {
        KeyValuePair<PolicyRule, PolicyAction>[] asked =
        [
            new(PolicyRule.BannedApis, added.ApiAction),
            new(PolicyRule.BannedConstructs, added.ConstructAction),
            new(PolicyRule.BannedText, added.TextAction),
            new(PolicyRule.ProtectedPaths, added.PathAction),
        ];

        return asked.Where(entry => !Rules(policy, entry.Key)).Aggregate(options, static (current, entry) => Raised(current, entry.Key, entry.Value));
    }

    private static bool Rules(JsonObject policy, PolicyRule rule) =>
        policy["rules"] is JsonObject entries && entries.Any(entry => ActionOf(entry, rule) is not null);

    private static PolicyAction? ActionOf(KeyValuePair<string, JsonNode?> entry, PolicyRule rule) =>
        PolicyRules.ByKey(entry.Key) is { } info && info.Rule == rule ? PolicySettings.Delta(entry.Value, info)?.Action : null;
}
