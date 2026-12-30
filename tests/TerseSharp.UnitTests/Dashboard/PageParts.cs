using System.Text.RegularExpressions;

namespace TerseSharp.UnitTests.Dashboard;

internal static partial class PageParts
{
    public static IEnumerable<string> In(string pages) => TestId.Matches(pages).Select(static match => match.Groups["id"].Value)
        .Concat(Component.Matches(pages).SelectMany(static match => Ids(match.Groups["component"].Value, match.Groups["name"].Value)))
        .Distinct(StringComparer.Ordinal)
        .Order(StringComparer.Ordinal);

    public static bool IsNamed(string part, HashSet<string> literals) =>
        part.EndsWith('-') ? literals.Any(literal => literal.StartsWith(part, StringComparison.Ordinal)) : literals.Contains(part);

    private static string[] Ids(string component, string name) => component switch
    {
        "StatTile" => ["tile-" + name],
        "ChartCard" => ["card-" + name, "table-" + name],
        "Segmented" => [name + "-"],
        "ConfirmButton" => [name, name + "-yes", name + "-no"],
        _ => [name],
    };

    [GeneratedRegex(@"data-testid=""(?:@\(\$"")?(?<id>[a-z][a-z-]+)")]
    private static partial Regex TestId { get; }

    [GeneratedRegex(@"<(?<component>StatTile|ChartCard|Segmented|ConfirmButton|EmptyState)\b[^>]*?\bName=""(?<name>[a-z-]+)")]
    private static partial Regex Component { get; }
}
