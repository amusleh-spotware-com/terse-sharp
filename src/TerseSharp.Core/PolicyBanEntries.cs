using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TerseSharp.Core;

internal static class PolicyBanEntries
{
    private const string MessageKey = "message";

    private const string ActionKey = "action";

    private const string PathsKey = "paths";

    private const string ExceptKey = "except";

    public static ImmutableArray<BannedApi> Apis(JsonObject bans, ImmutableArray<string>.Builder ignored) =>
        Listed(bans, new BanSection("apis", BanIds.IsId), ignored);

    public static ImmutableArray<BannedApi> Texts(JsonObject bans, ImmutableArray<string>.Builder ignored) =>
        Listed(bans, new BanSection("text", TextPattern.IsReadable), ignored);

    public static ImmutableArray<BannedApi> Paths(JsonObject bans, ImmutableArray<string>.Builder ignored) =>
        Listed(bans, new BanSection(PathsKey, PolicyOverride.IsUsablePath), ignored);

    private static ImmutableArray<BannedApi> Listed(JsonObject bans, BanSection section, ImmutableArray<string>.Builder ignored)
    {
        var entries = ImmutableArray.CreateBuilder<BannedApi>();
        var origin = "bans." + section.Key;

        foreach (var (id, value) in PolicyBanSettings.Entries(bans, section.Key, ignored))
        {
            if (section.IsId(id) && Entry(id, value) is { } entry)
                entries.Add(entry with { Origin = origin });
            else
                ignored.Add(origin + "." + id);
        }

        return entries.ToImmutable();
    }

    public static PolicyAction? ActionOf(JsonNode? value) => value?.GetValueKind() switch
    {
        JsonValueKind.True => PolicyAction.Warn,
        JsonValueKind.False => PolicyAction.Off,
        JsonValueKind.String => PolicySettings.ParseAction(value.GetValue<string>()),
        _ => null,
    };

    public static string? OneLine(string text) =>
        text.ReplaceLineEndings(" ").Trim().TrimEnd('.') is { Length: > 0 } line ? line : null;

    private static BannedApi? Entry(string id, JsonNode? value) => (value, ActionOf(value)) switch
    {
        (JsonObject declared, _) => Detailed(id, declared),
        (_, { } action) => new BannedApi(id, null, action),
        (JsonValue text, null) when text.GetValueKind() is JsonValueKind.String => new BannedApi(id, OneLine(text.GetValue<string>()), PolicyAction.Warn),
        _ => null,
    };

    private static BannedApi? Detailed(string id, JsonObject declared)
    {
        var action = declared[ActionKey] is { } named ? ActionOf(named) : PolicyAction.Warn;

        if (action is not { } known || declared.Any(static entry => !IsReadable(entry.Key, entry.Value)))
            return null;

        return new BannedApi(id, declared[MessageKey] is { } text ? OneLine(text.GetValue<string>()) : null, known) { Scope = ScopeOf(declared) };
    }

    private static BanScope ScopeOf(JsonObject declared) => declared.ContainsKey(PathsKey) || declared.ContainsKey(ExceptKey)
        ? new BanScope(PathsOf(declared[PathsKey]), PathsOf(declared[ExceptKey]))
        : BanScope.Everywhere;

    private static ImmutableArray<string> PathsOf(JsonNode? node) =>
        node is JsonArray entries ? [.. entries.OfType<JsonNode>().Select(static entry => entry.GetValue<string>())] : [];

    private static bool IsPathList(JsonNode? node) =>
        node is JsonArray { Count: > 0 } entries && entries.All(static entry => entry?.GetValueKind() is JsonValueKind.String && PolicyOverride.IsUsablePath(entry.GetValue<string>()));

    private static bool IsReadable(string key, JsonNode? value) => key switch
    {
        ActionKey => true,
        MessageKey => value?.GetValueKind() is null or JsonValueKind.String,
        PathsKey or ExceptKey => IsPathList(value),
        _ => false,
    };
}

internal readonly record struct BanSection(string Key, Func<string, bool> IsId);
