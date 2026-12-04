using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;

namespace TerseSharp.Server;

internal enum AliasShape
{
    Renamed,
    Inverted,
    Rooted,
    Listed,
}

internal sealed record ParameterAlias(string Tool, string Alias, string Canonical, FrozenDictionary<string, bool>? Values = null, AliasShape Shape = AliasShape.Renamed);

internal sealed record ParameterSteer(string Tool, string Name, string Text);

internal readonly record struct NameBinding(string Passed, string Declared);

internal static class NearMiss
{
    private static readonly FrozenDictionary<string, string> Twins = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["symbol"] = "symbolId",
        ["symbolId"] = "symbol",
        ["path"] = "glob",
        ["glob"] = "path",
        ["pattern"] = "query",
        ["query"] = "pattern",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static string? Bind(Tool? tool, IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is not { Count: > 0, IsReadOnly: false })
            return null;

        var bindings = Resolved(tool, arguments);

        foreach (var (passed, declared) in bindings)
        {
            arguments[declared] = arguments[passed];
            arguments.Remove(passed);
        }

        return Note(bindings);
    }

    public static string? Bind(Tool? tool, JsonObject arguments)
    {
        var bindings = Resolved(tool, BatchRun.Arguments(arguments));

        foreach (var (passed, declared) in bindings)
        {
            var value = arguments[passed];
            arguments.Remove(passed);
            arguments[declared] = value;
        }

        return Note(bindings);
    }

    public static CallToolResult Noted(CallToolResult result, string? bound)
    {
        if (bound is not null)
            TrailingNote.Append(result, bound);

        return result;
    }

    private static string? Note(List<NameBinding> bindings) => bindings.Count is 0
        ? null
        : "bound " + string.Join(", ", bindings.Select(binding => binding.Passed + " -> " + binding.Declared));

    private static List<NameBinding> Resolved(Tool? tool, IDictionary<string, JsonElement> supplied)
    {
        if (tool is not { Annotations.ReadOnlyHint: true } || !tool.InputSchema.TryGetProperty("properties", out var declared))
            return [];

        List<NameBinding> bindings = [];

        foreach (var (passed, value) in supplied.Where(argument => Unknown(argument.Key, declared)))
        {
            if (NameMatch.Find(passed, value, declared) is not { } match || Taken(match, supplied, bindings))
                return [];

            bindings.Add(new(passed, match));
        }

        return bindings;
    }

    private static bool Unknown(string name, JsonElement declared) => !name.StartsWith('_') && !declared.TryGetProperty(name, out _);

    private static bool Taken(string match, IDictionary<string, JsonElement> supplied, List<NameBinding> bindings)
    {
        string[] rivals = [match, Twins.GetValueOrDefault(match, match)];

        return Array.Exists(rivals, rival => supplied.ContainsKey(rival) || bindings.Exists(binding => string.Equals(binding.Declared, rival, StringComparison.Ordinal)));
    }
}

internal static class NameMatch
{
    private const int MinOverlap = 3;

    private static readonly string[] NameTargets = ["symbolId", "query"];

    public static string? Find(string passed, JsonElement value, JsonElement declared)
    {
        var kind = Kind(value);
        string[] fitting = [.. declared.EnumerateObject().Where(property => Fits(property.Value, kind)).Select(property => property.Name)];

        return passed switch
        {
            "regex" => null,
            "name" => Array.Find(NameTargets, target => fitting.Contains(target, StringComparer.Ordinal)),
            _ => ToolArgumentFilter.Synonym(passed, fitting) ?? Only(passed, fitting),
        };
    }

    private static string? Only(string passed, string[] fitting)
    {
        var near = passed.Length < MinOverlap || Negates(passed) ? [] : Array.FindAll(fitting, entry => Overlaps(passed, entry));

        return near is [var only] ? only : null;
    }

    private static bool Negates(string passed) =>
        passed.EndsWith("Exclude", StringComparison.OrdinalIgnoreCase) || passed.EndsWith("Only", StringComparison.OrdinalIgnoreCase) || passed.EndsWith("Not", StringComparison.OrdinalIgnoreCase);

    private static bool Overlaps(string passed, string entry) =>
        passed.StartsWith(entry, StringComparison.OrdinalIgnoreCase) || entry.StartsWith(passed, StringComparison.OrdinalIgnoreCase);

    private static bool Fits(JsonElement schema, string kind) =>
        schema.ValueKind is JsonValueKind.Object && schema.TryGetProperty("type", out var type) && type.GetRawText().Contains(kind, StringComparison.Ordinal);

    private static string Kind(JsonElement value) => value.ValueKind switch
    {
        _ when ToolArgumentFilter.ArrayShaped(value) => "\"array\"",
        JsonValueKind.String => "\"string\"",
        JsonValueKind.Number => "\"integer\"",
        JsonValueKind.True or JsonValueKind.False => "\"boolean\"",
        _ => "-",
    };
}

internal static class ParameterAliases
{
    private static readonly FrozenDictionary<string, bool> OutputModes = new Dictionary<string, bool>(StringComparer.Ordinal)
    {
        ["content"] = false,
        ["count"] = true,
        ["files_with_matches"] = true,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static ImmutableArray<ParameterAlias> All { get; } =
    [
        new("get_type_outline", "typeName", "symbol"),
        new("get_type_outline", "symbols", "symbolIds"),
        new("get_symbol", "symbols", "symbolIds"),
        new("get_symbol_source", "symbols", "symbolIds"),
        new("load_workspace", "name", "path"),
        new("add_member", "code", "declaration"),
        new("add_member", "content", "declaration"),
        new("add_member", "symbolIds", "typeSymbolIds"),
        new("replace_symbol", "code", "declaration"),
        new("replace_symbol", "content", "declaration"),
        new("replace_symbol", "newSource", "declaration"),
        new("list_projects", "contains", "filter"),
        new("find_registrations", "service", "query"),
        new("read_text", "offset", "startLine"),
        new("read_text", "limit", "maxLines"),
        new("read_text", "root", "path", Shape: AliasShape.Rooted),
        new("changed_files", "tracked", "untracked", Shape: AliasShape.Inverted),
        new("diff_text", "context", "unified"),
        new("find_files", "paths", "globs"),
        new("search_text", "-C", "context"),
        new("search_text", "-A", "context"),
        new("search_text", "-B", "context"),
        new("search_text", "output_mode", "countOnly", OutputModes),
        new("search_text", "globs", "paths"),
        new("search_regex", "-C", "context"),
        new("search_regex", "-A", "context"),
        new("search_regex", "-B", "context"),
        new("search_regex", "output_mode", "countOnly", OutputModes),
        new("search_regex", "globs", "paths"),
        new("search_regex", "patterns", "queries"),
        new("search_regex", "onlyMatching", "matchesOnly"),
        new("read_text", "range", "lines"),
        new("add_member", "typeId", "typeSymbolId"),
        new("find_files", "patterns", "globs"),
        new("edit_text", "old", "oldText"),
        new("edit_text", "new", "newText"),
        new("get_type_outline", "type", "symbolId"),
        new("get_diagnostics", "paths", "path", Shape: AliasShape.Listed),
    ];

    private static readonly FrozenDictionary<string, ParameterAlias[]> ByTool = All
        .GroupBy(alias => alias.Tool, StringComparer.Ordinal)
        .ToFrozenDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);

    public static void Apply(string? tool, IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is not { Count: > 0, IsReadOnly: false })
            return;

        foreach (var alias in For(tool))
        {
            if (!arguments.TryGetValue(alias.Alias, out var value) || Bound(alias, value, arguments.TryGetValue(alias.Canonical, out var current) ? current : null) is not { } converted)
                continue;

            arguments.Remove(alias.Alias);
            arguments[alias.Canonical] = converted;
        }
    }

    public static void Apply(string? tool, JsonObject arguments)
    {
        foreach (var alias in For(tool))
        {
            if (!arguments.TryGetPropertyValue(alias.Alias, out var value) || Bound(alias, value, arguments.ContainsKey(alias.Canonical), arguments[alias.Canonical]) is not { } converted)
                continue;

            arguments.Remove(alias.Alias);
            arguments[alias.Canonical] = converted;
        }
    }

    private static ReadOnlySpan<ParameterAlias> For(string? tool) =>
        tool is not null && ByTool.TryGetValue(tool, out var aliases) ? aliases : [];

    private static JsonElement? Bound(ParameterAlias alias, JsonElement value, JsonElement? current) => (alias.Shape, current) switch
    {
        (AliasShape.Rooted, { } path) => Rooted(Text(value), Text(path)) is { } joined ? Quoted(joined) : null,
        (AliasShape.Rooted, null) => null,
        (AliasShape.Listed, _) => ListedAlias.Bound(value, current),
        (_, null) => Converted(alias, value),
        _ => null,
    };

    private static JsonNode? Bound(ParameterAlias alias, JsonNode? value, bool present, JsonNode? current) => (alias.Shape, present) switch
    {
        (AliasShape.Rooted, true) => Rooted(Text(value), Text(current)) is { } joined ? JsonValue.Create(joined) : null,
        (AliasShape.Rooted, false) => null,
        (AliasShape.Listed, _) => ListedAlias.Bound(value, present, current),
        (_, false) => Converted(alias, value),
        _ => null,
    };

    private static string? Rooted(string? root, string? path) =>
        Qualified(root) && path is { Length: > 0 } && !Path.IsPathFullyQualified(path) ? Path.Join(root, path) : null;

    private static bool Qualified(string? root) => root is { Length: > 0 } && Path.IsPathFullyQualified(root);

    private static JsonElement? Converted(ParameterAlias alias, JsonElement value) => (alias.Shape, alias.Values, value.ValueKind) switch
    {
        (AliasShape.Inverted, _, JsonValueKind.True or JsonValueKind.False) => Flag(value.ValueKind is JsonValueKind.False),
        (AliasShape.Inverted, _, _) => null,
        (_, null, _) => value,
        (_, { } values, JsonValueKind.String) when values.TryGetValue(value.GetString()!, out var flag) => Flag(flag),
        _ => null,
    };

    private static JsonNode? Converted(ParameterAlias alias, JsonNode? value) => (alias.Shape, alias.Values, value) switch
    {
        (_, _, null) => null,
        (AliasShape.Inverted, _, JsonValue flag) when flag.TryGetValue<bool>(out var on) => JsonValue.Create(!on),
        (AliasShape.Inverted, _, _) => null,
        (_, null, _) => value,
        (_, { } values, JsonValue text) when text.TryGetValue<string>(out var mode) && values.TryGetValue(mode, out var flag) => JsonValue.Create(flag),
        _ => null,
    };

    private static string? Text(JsonElement value) => value.ValueKind is JsonValueKind.String ? value.GetString() : null;

    internal static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static JsonElement Flag(bool on) => JsonElement.Parse(on ? "true" : "false");

    internal static JsonElement Quoted(string text) => JsonElement.Parse(string.Concat("\"", JsonEncodedText.Encode(text).Value, "\""));

    public static ImmutableArray<ParameterSteer> Steers { get; } =
        [
            new("get_file_outline", "verbose", "read_text path=<file> verbose=true returns a .cs file's text; get_file_outline has no verbose form"),
        ];

    public static string Steer(string? tool, string[] unknown)
    {
        foreach (var steer in Steers)
        {
            if (string.Equals(steer.Tool, tool, StringComparison.Ordinal) && unknown.Contains(steer.Name, StringComparer.Ordinal))
                return "; " + steer.Text;
        }

        return string.Empty;
    }
}
