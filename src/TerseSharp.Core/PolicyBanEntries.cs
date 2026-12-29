using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TerseSharp.Core;

internal static class PolicyBanEntries
{
    private const string MessageKey = "message";

    private const string ActionKey = "action";

    public static ImmutableArray<BannedApi> Apis(JsonObject bans, ImmutableArray<string>.Builder ignored)
    {
        var entries = ImmutableArray.CreateBuilder<BannedApi>();

        foreach (var (id, value) in PolicyBanSettings.Entries(bans, "apis", ignored))
        {
            if (BanIds.IsId(id) && Entry(id, value) is { } entry)
                entries.Add(entry);
            else
                ignored.Add("bans.apis." + id);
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

        return new BannedApi(id, declared[MessageKey] is { } text ? OneLine(text.GetValue<string>()) : null, known);
    }

    private static bool IsReadable(string key, JsonNode? value) => key switch
    {
        ActionKey => true,
        MessageKey => value?.GetValueKind() is null or JsonValueKind.String,
        _ => false,
    };
}
