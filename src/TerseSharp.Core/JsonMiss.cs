using System.Text.Json;

namespace TerseSharp.Core;

internal static class JsonMiss
{
    private const int MaxNamed = 20;

    internal static TerseError Explained(JsonQuery query, JsonStep step, int resolved, Utf8JsonReader container)
    {
        var prefix = resolved is 0 ? "$" : query.Path[..resolved];

        return Errors.Invalid(
            string.Create(CultureInfo.InvariantCulture, $"no node at {query.Path[..step.End]} in '{query.Label}' - {prefix} is {Described(step, container)}"),
            string.Create(CultureInfo.InvariantCulture, $"continue from {prefix} with a step it has; {JsonPath.Grammar}"));
    }

    private static string Described(JsonStep step, Utf8JsonReader container) => container.TokenType switch
    {
        JsonTokenType.StartObject => Keyed(Keys(container), step.Name),
        JsonTokenType.StartArray => string.Create(CultureInfo.InvariantCulture, $"an array of {Elements(container)} elements, addressed from [0]"),
        var scalar => string.Create(CultureInfo.InvariantCulture, $"a {scalar} value with nothing below it"),
    };

    private static string Keyed(List<string> keys, string? name)
    {
        var shown = string.Join(", ", keys.OrderByDescending(key => Near(key, name)).Take(MaxNamed));
        var hidden = keys.Count > MaxNamed ? string.Create(CultureInfo.InvariantCulture, $" (+{keys.Count - MaxNamed} more)") : string.Empty;

        return string.Create(CultureInfo.InvariantCulture, $"an object with {keys.Count} keys: {shown}{hidden}");
    }

    private static bool Near(string key, string? name) => name is not null
        && (key.Contains(name, StringComparison.OrdinalIgnoreCase) || name.Contains(key, StringComparison.OrdinalIgnoreCase));

    private static List<string> Keys(Utf8JsonReader container)
    {
        List<string> keys = [];

        while (container.Read() && container.TokenType is JsonTokenType.PropertyName)
        {
            keys.Add(container.GetString()!);
            container.Read();
            container.Skip();
        }

        return keys;
    }

    private static int Elements(Utf8JsonReader container)
    {
        var count = 0;

        while (container.Read() && container.TokenType is not JsonTokenType.EndArray)
        {
            count++;
            container.Skip();
        }

        return count;
    }
}
