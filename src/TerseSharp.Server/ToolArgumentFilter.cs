using System.Collections.Frozen;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace TerseSharp.Server;

internal static class ToolArgumentFilter
{
    public static McpRequestFilter<CallToolRequestParams, CallToolResult> Structured => next => async (request, cancellationToken) =>
{
    ParameterAliases.Apply(request.Params?.Name, request.Params?.Arguments);

    var bound = NearMiss.Bind((request.MatchedPrimitive as McpServerTool)?.ProtocolTool, request.Params?.Arguments);

    if ((Unrecognized(request) ?? Destringified(request)) is { } rejected)
        return Failed(rejected);
    try
    {
        return NearMiss.Noted(await next(request, cancellationToken).ConfigureAwait(false), bound);
    }
    catch (ArgumentException exception)
    {
        return Failed(Rejected(request, exception));
    }
    catch (OperationCanceledException)
    {
        return Failed(Errors.Cancelled());
    }
    catch (Exception exception)
    {
        return Failed(Uncoercible(request, exception));
    }
};

    private static TerseError Uncoercible(RequestContext<CallToolRequestParams> request, Exception exception)
    {
        if (exception is not (JsonException or InvalidCastException or FormatException or NotSupportedException))
            return Errors.Internal(exception);

        var schema = Schema(request);

        return Errors.Invalid(
            string.Create(
                CultureInfo.InvariantCulture,
                $"{request.Params?.Name} rejected the call: {exception.GetType().Name}: {exception.Message}") + Located(request, exception),
            Remedy(Required(schema), Accepted(schema)) + ToolExamples.Suffix(request.Params?.Name));
    }
    private static TerseError Rejected(RequestContext<CallToolRequestParams> request, ArgumentException exception)
    {
        var schema = Schema(request);
        var supplied = request.Params?.Arguments;
        var accepted = Accepted(schema);
        var required = Required(schema);
        var missing = required.Where(name => supplied is null || !supplied.ContainsKey(name)).ToArray();
        var unrecognized = supplied is null
            ? []
            : supplied.Keys.Where(name => !accepted.Contains(name, StringComparer.Ordinal)).ToArray();

        return Errors.Invalid(
            request.Params?.Name + " rejected the call: " + Reason(exception, missing, unrecognized),
            Remedy(required, accepted) + NearestHint(unrecognized, accepted) + Drift(unrecognized) + ToolExamples.Suffix(request.Params?.Name));
    }
    private static string Reason(ArgumentException exception, string[] missing, string[] unrecognized) =>
        Detail(missing, unrecognized) is { Length: > 0 } detail ? detail : exception.Message;

    private static string Detail(string[] missing, string[] unrecognized) => (missing, unrecognized) switch
    {
        ([], []) => string.Empty,
        (_, []) => "missing " + string.Join(", ", missing),
        ([], _) => "unrecognized " + string.Join(", ", unrecognized),
        _ => "missing " + string.Join(", ", missing) + "; unrecognized " + string.Join(", ", unrecognized),
    };

    private static string Remedy(string[] required, string[] accepted) => accepted.Length is 0
        ? "call tools/list and pass exactly the parameters this tool declares"
        : "required: " + Listed(required) + "; accepted: " + string.Join(", ", accepted);

    private static string Listed(string[] names) => names.Length is 0 ? "none" : string.Join(", ", names);

    private static CallToolResult Failed(TerseError error) => new()
    {
        IsError = true,
        Content = [new TextContentBlock { Text = error.Render() }],
    };

    private static JsonElement? Schema(RequestContext<CallToolRequestParams> request) =>
        request.MatchedPrimitive is McpServerTool tool ? tool.ProtocolTool.InputSchema : null;

    private static string[] Required(JsonElement? schema)
    {
        if (schema is not { } element
            || !element.TryGetProperty("required", out var required)
            || required.ValueKind is not JsonValueKind.Array)
        {
            return [];
        }

        var names = new List<string>();

        foreach (var item in required.EnumerateArray())
        {
            if (item.GetString() is { Length: > 0 } name)
                names.Add(name);
        }

        return [.. names];
    }

    private static string[] Accepted(JsonElement? schema)
    {
        if (schema is not { } element
            || !element.TryGetProperty("properties", out var properties)
            || properties.ValueKind is not JsonValueKind.Object)
        {
            return [];
        }

        var names = new List<string>();

        foreach (var property in properties.EnumerateObject())
            names.Add(property.Name);

        return [.. names];
    }

    private static string[] Arrays(JsonElement? schema)
    {
        if (schema is not { } element
            || !element.TryGetProperty("properties", out var properties)
            || properties.ValueKind is not JsonValueKind.Object)
        {
            return [];
        }

        var names = new List<string>();

        foreach (var property in properties.EnumerateObject())
        {
            if (property.Value.TryGetProperty("items", out _))
                names.Add(property.Name);
        }

        return [.. names];
    }

    private static string Located(RequestContext<CallToolRequestParams> request, Exception exception)
    {
        if (exception is not JsonException json || json.BytePositionInLine is not { } offset || request.Params?.Arguments is not { Count: > 0 } supplied)
            return string.Empty;

        var candidates = new List<string>();

        foreach (var name in Arrays(Schema(request)))
        {
            if (supplied.TryGetValue(name, out var value) && offset < value.GetRawText().Length)
                candidates.Add(name);
        }

        return Attributed(json, supplied, candidates, offset);
    }

    private static string Attributed(
            JsonException json,
            IDictionary<string, JsonElement> supplied,
            List<string> candidates,
            long offset)
    {
        var named = candidates.Find(candidate => json.Path is { Length: > 0 } path && path.Contains(candidate, StringComparison.Ordinal));

        if (named is not null)
            return "\n" + Quoted(named, supplied[named], offset, json.Path);

        return candidates switch
        {
            [] => string.Empty,
            [var only] => "\n" + Quoted(only, supplied[only], offset, json.Path),
            _ => string.Create(
                CultureInfo.InvariantCulture,
                $"\nthe value that failed is one of the array parameters {string.Join(", ", candidates)}, at byte {offset} of its own JSON; the exception does not say which"),
        };
    }

    private static string Quoted(string name, JsonElement value, long offset, string? path)
    {
        var raw = value.GetRawText();
        var from = (int)Math.Max(0, offset - Window);
        var to = (int)Math.Min(raw.Length, offset + Window);
        var entry = Entry(raw, offset);
        var at = entry < 0
            ? string.Create(CultureInfo.InvariantCulture, $"{name} is the array parameter that failed to bind")
            : string.Create(CultureInfo.InvariantCulture, $"{name}[{entry}] is the entry that failed to bind");

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{at}{Pathed(path)}; byte {offset} of the {raw.Length} characters of {name} falls near: {raw.AsSpan(from, to - from)}");
    }

    private const int Window = 40;

    private static TerseError? Unrecognized(RequestContext<CallToolRequestParams> request)
    {
        var schema = Schema(request);

        return request.Params?.Arguments is not { Count: > 0 } supplied
            ? null
            : Unrecognized(request.Params?.Name, supplied.Keys, () => Required(schema), Accepted(schema), Arrays(schema), name => supplied.TryGetValue(name, out var value) && ArrayShaped(value));
    }

    public static TerseError? Unrecognized(string? tool, IEnumerable<string> supplied, Func<string[]> required, string[] accepted, string[]? arrays = null, Func<string, bool>? arrayed = null)
    {
        if (accepted.Length is 0)
            return null;

        var unknown = supplied
            .Where(name => !name.StartsWith('_') && !accepted.Contains(name, StringComparer.Ordinal))
            .ToArray();

        return unknown.Length is 0
            ? null
            : Errors.Invalid(
                tool + " rejected the call: unrecognized " + string.Join(", ", unknown),
                Remedy(required(), accepted) + NearestHint(unknown, accepted, arrays, arrayed) + ParameterAliases.Steer(tool, unknown) + PluralHint(unknown, arrays) + GlobHint(unknown, accepted) + Drift(unknown) + ToolExamples.Suffix(tool));
    }

    private static readonly FrozenSet<string> KnownPlurals =
        FrozenSet.ToFrozenSet(RepeatSteer.Plural.Values.Append("cultures"), StringComparer.Ordinal);

    private static string PluralHint(string[] unknown, string[]? arrays) =>
        arrays is { Length: > 0 } declared && Array.Exists(unknown, KnownPlurals.Contains)
            ? "; this tool's list parameter is " + string.Join(", ", declared)
            : string.Empty;

    private static int Entry(string raw, long offset)
    {
        var index = -1;

        try
        {
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(raw));

            while (reader.Read() && reader.TokenStartIndex < offset)
            {
                if (reader.CurrentDepth is 1 && reader.TokenType is JsonTokenType.StartObject)
                    index++;
            }
        }
        catch (JsonException)
        {
            return index;
        }

        return index;
    }

    private static string Pathed(string? path) =>
            path is { Length: > 0 } json ? " (json path " + json + ")" : string.Empty;

    private static string GlobHint(string[] unknown, string[] accepted)
    {
        if (!unknown.Contains("glob", StringComparer.Ordinal))
            return string.Empty;

        if (accepted.Contains("paths", StringComparer.Ordinal))
            return "; this tool takes the glob in paths=, e.g. paths=[\"src/**/*.cs\"]";

        return accepted.Contains("path", StringComparer.Ordinal)
            ? "; this tool takes the glob in path=, e.g. path=\"src/**/*.cs\""
            : string.Empty;
    }

    private static string Drift(string[] unrecognized) => unrecognized.Length is 0
        ? string.Empty
        : "; running terse=" + Running() + " - a parameter absent from that set is version drift, not a typo";

    private static string Running() => UpdateSettings.Version() is { Length: > 0 } version ? version : "unknown";

    private static readonly FrozenDictionary<string, string[]> Synonyms =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["content"] = ["declaration", "declarations", "newText"],
            ["code"] = ["declaration", "declarations"],
            ["body"] = ["declaration", "declarations"],
            ["find"] = ["oldText", "query"],
            ["replace"] = ["newText"],
            ["filter"] = ["contains", "test"],
            ["text"] = ["content", "newText", "query"],
            ["file"] = ["path"],
            ["dir"] = ["path", "root"],
            ["regex"] = ["query", "pattern"],
            ["limit"] = ["maxResults", "maxLines"],
            ["head_limit"] = ["maxResults", "maxLines"],
            ["max_results"] = ["maxResults"],
            ["maxBytes"] = ["maxChars"],
            ["maxResults"] = ["maxLines", "maxChars"],
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private static string? Prefixed(string name, string[] accepted) => name.Length < 3
        ? null
        : Array.Find(accepted, entry => !string.Equals(name, entry, StringComparison.Ordinal)
            && (name.StartsWith(entry, StringComparison.OrdinalIgnoreCase) || entry.StartsWith(name, StringComparison.OrdinalIgnoreCase)));

    private const int MinSharedPrefix = 4;

    internal static bool ArrayShaped(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Array => true,
        JsonValueKind.String => value.GetString().AsSpan().Trim() is ['[', .., ']'],
        _ => false,
    };

    private static string? Nearest(string name, string[] accepted, string[] arrays) =>
        arrays.Length is 0 ? Nearest(name, accepted) : Nearest(name, arrays) ?? Shared(name, arrays) ?? Nearest(name, accepted);

    private static string? Shared(string name, string[] arrays)
    {
        string? best = null;
        var longest = MinSharedPrefix - 1;

        foreach (var entry in arrays)
        {
            var shared = name.AsSpan().CommonPrefixLength(entry);

            if (shared > longest && !string.Equals(name, entry, StringComparison.Ordinal))
                (best, longest) = (entry, shared);
        }

        return best;
    }

    private static string? Nearest(string name, string[] accepted) => Synonym(name, accepted) ?? Prefixed(name, accepted);

    internal static string? Synonym(string name, string[] accepted) =>
        Array.Find(Synonyms.GetValueOrDefault(name, []), candidate => accepted.Contains(candidate, StringComparer.Ordinal));

    private static string NearestHint(string[] unknown, string[] accepted, string[]? arrays = null, Func<string, bool>? arrayed = null)
    {
        var hints = new List<string>(unknown.Length);

        foreach (var name in unknown)
        {
            if (Nearest(name, accepted, arrayed?.Invoke(name) is true ? arrays ?? [] : []) is { } match)
                hints.Add(string.Create(CultureInfo.InvariantCulture, $"{name} -> {match}"));
        }

        return hints.Count is 0 ? string.Empty : "; did you mean " + string.Join(", ", hints) + "?";
    }

    private static TerseError? Destringified(RequestContext<CallToolRequestParams> request)
    {
        if (request.Params?.Arguments is not { Count: > 0, IsReadOnly: false } supplied)
            return null;

        var schema = Schema(request);

        foreach (var name in Arrays(schema))
        {
            if (!supplied.TryGetValue(name, out var value) || value.ValueKind is not JsonValueKind.String)
                continue;

            if (Parsed(value) is not { } array)
                return StringSent(request.Params.Name, name, Remedy(Required(schema), Accepted(schema)) + ToolExamples.Suffix(request.Params.Name));

            supplied[name] = array;
        }

        return null;
    }

    private static JsonElement? Parsed(JsonElement value)
    {
        if (!ArrayShaped(value))
            return null;

        try
        {
            using var document = JsonDocument.Parse(value.GetString() ?? string.Empty);

            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static TerseError StringSent(string? tool, string name, string remedy) => Errors.Invalid(
        string.Create(CultureInfo.InvariantCulture, $"{tool} rejected the call: {name} was sent as a string - pass a JSON array"),
        string.Create(CultureInfo.InvariantCulture, $"send {name} as a JSON array, e.g. {name}=[\"first\", \"second\"], not as a string that holds one; ") + remedy);

    internal static bool ArrayShaped(JsonNode? value) => value switch
    {
        JsonArray => true,
        JsonValue scalar when scalar.TryGetValue<JsonElement>(out var element) => ArrayShaped(element),
        _ => false,
    };
}
