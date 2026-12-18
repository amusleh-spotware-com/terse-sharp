using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TerseSharp.Server;

internal static partial class ResponsePaths
{
    internal static List<string> Mentioned(JsonNode? response) => Collected(response, MentionedPath());

    internal static List<string> Located(JsonNode? response) => Collected(response, LocatedPath());

    private static List<string> Collected(JsonNode? response, Regex pattern)
    {
        var found = new List<string>();

        foreach (var text in Texts(response))
            Collect(text, pattern, found);

        return found;
    }

    private static IEnumerable<string> Texts(JsonNode? node) => node switch
    {
        JsonValue value when value.TryGetValue(out string? text) => [text],
        JsonArray array => array.SelectMany(Texts),
        JsonObject members => members.SelectMany(member => Texts(member.Value)),
        _ => [],
    };

    private static void Collect(ReadOnlySpan<char> text, Regex pattern, List<string> found)
    {
        foreach (var match in pattern.EnumerateMatches(text))
            found.Add(text.Slice(match.Index, match.Length).ToString());
    }

    [GeneratedRegex(@"(?:[A-Za-z]:)?[\\/]?(?:[\w.\-]+[\\/])+[\w.\-]+\.(?:cs|razor|cshtml|xaml|axaml|resx|resw|csproj|props|targets|slnx|sln|slnf|json|md)(?!\w)")]
    private static partial Regex MentionedPath();

    [GeneratedRegex(@"(?m)(?<=^[ \t]*)(?:[A-Za-z]:)?[\\/]?(?:[\w.\-]+[\\/])+[\w.\-]+\.(?:cs|razor|cshtml|xaml|axaml|resx|resw|csproj|props|targets|slnx|sln|slnf|json|md)(?=:\d)")]
    private static partial Regex LocatedPath();
}
