using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TerseSharp.Core;

internal sealed record BanSwitches(string Key, FrozenSet<string> Names, FrozenDictionary<string, PolicyAction> Held);

internal static class PolicyBanSettings
{
    private const string Section = "bans";

    private static readonly FrozenSet<string> Keys = new[] { "apis", "file", "presets", "constructs" }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string> Constructs = new[]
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

        return Raised(options with { Bans = Read(bans, options.Bans, ignored) });
    }

    public static PolicyOptions Raised(PolicyOptions options) =>
        Raised(Raised(options, PolicyRule.BannedApis, options.Bans.ApiAction), PolicyRule.BannedConstructs, options.Bans.ConstructAction);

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
        };
    }

    private static FrozenDictionary<string, PolicyAction> Switched(JsonObject bans, BanSwitches switches, ImmutableArray<string>.Builder ignored)
    {
        var actions = switches.Held.ToDictionary(StringComparer.Ordinal);

        foreach (var (key, value) in Entries(bans, switches.Key, ignored))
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

    private static PolicyOptions Raised(PolicyOptions options, PolicyRule rule, PolicyAction strongest)
    {
        if (strongest is PolicyAction.Off)
            return options;

        var held = options.Limit(rule).Action;

        return new PolicyRuleDelta(rule, strongest > held ? strongest : held, null).Applied(options);
    }
}
