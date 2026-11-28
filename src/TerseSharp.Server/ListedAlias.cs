using System.Text.Json;
using System.Text.Json.Nodes;
using TerseSharp.Server.Tools;

namespace TerseSharp.Server;

internal static class ListedAlias
{
    public static JsonElement? Bound(JsonElement value, JsonElement? current) => current switch
    {
        null => Joined(null, Entries(value)) is { } joined ? ParameterAliases.Quoted(joined) : null,
        { ValueKind: JsonValueKind.String } path => Joined(path.GetString(), Entries(value)) is { } joined ? ParameterAliases.Quoted(joined) : null,
        _ => null,
    };

    public static JsonNode? Bound(JsonNode? value, bool present, JsonNode? current) => (present, ParameterAliases.Text(current)) switch
    {
        (false, _) => Joined(null, Entries(value)) is { } joined ? JsonValue.Create(joined) : null,
        (true, { } path) => Joined(path, Entries(value)) is { } joined ? JsonValue.Create(joined) : null,
        _ => null,
    };

    private static string? Joined(string? path, string[]? entries) =>
        entries is { Length: > 0 } && Fits(path, entries) ? Concatenated(path, entries) : null;

    private static bool Fits(string? path, string[] entries) =>
        Room(path, entries) && Array.TrueForAll(entries, Joinable) && JoinablePath(path);

    private static bool JoinablePath(string? path) => path is not { Length: > 0 } || Joinable(path);

    private static bool Room(string? path, string[] entries) =>
        entries.Length + (path is { Length: > 0 } ? 1 : 0) <= PluralPaths.MaxPaths;

    private static bool Joinable(string entry) =>
        !entry.AsSpan().IsWhiteSpace() && entry.AsSpan().IndexOfAny(',', '{', '}') < 0;

    private static string Concatenated(string? path, string[] entries) => (path, entries) switch
    {
        ({ Length: > 0 }, _) => string.Concat("{", path, ",", string.Join(',', entries), "}"),
        (_, [var single]) => single,
        _ => string.Concat("{", string.Join(',', entries), "}"),
    };

    private static string[]? Entries(JsonElement value)
    {
        if (value.ValueKind is not JsonValueKind.Array)
            return null;

        var entries = new string[value.GetArrayLength()];
        var index = 0;

        foreach (var entry in value.EnumerateArray())
        {
            if (entry.ValueKind is not JsonValueKind.String)
                return null;

            entries[index++] = entry.GetString()!;
        }

        return entries;
    }

    private static string[]? Entries(JsonNode? value)
    {
        if (value is not JsonArray array)
            return null;

        var entries = new string[array.Count];

        for (var index = 0; index < array.Count; index++)
        {
            if (ParameterAliases.Text(array[index]) is not { } entry)
                return null;

            entries[index] = entry;
        }

        return entries;
    }
}
