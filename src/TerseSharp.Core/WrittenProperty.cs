using System.Xml.Linq;

namespace TerseSharp.Core;

internal readonly record struct WrittenProperty(string Name, string Value, bool IsFixed)
{
    private static readonly string[] Varying = ["Configuration", "Platform", "TargetFramework", "RuntimeIdentifier"];

    public static WrittenProperty[] In(XDocument document) =>
    [
        .. document.Descendants()
            .Where(static node => node.Parent?.Name.LocalName is "PropertyGroup")
            .Select(static node => new WrittenProperty(node.Name.LocalName, node.Value.Trim(), Holds(node, node.Name.LocalName) && !Varying.Contains(node.Name.LocalName, StringComparer.OrdinalIgnoreCase))),
    ];

    public static bool Holds(XElement node, string name) =>
        !node.Ancestors().Any(static parent => parent.Name.LocalName is "Choose" or "Target")
        && node.AncestorsAndSelf().All(held => IsHarmless(held.Attribute("Condition")?.Value ?? string.Empty, name));

    private static bool IsHarmless(string condition, string name)
    {
        var text = condition.Replace(" ", string.Empty, StringComparison.Ordinal);

        return text.Length is 0
            || text.Equals($"'$({name})'==''", StringComparison.OrdinalIgnoreCase)
            || (text.StartsWith("Exists(", StringComparison.OrdinalIgnoreCase) && !Array.Exists(Varying, varying => text.Contains("$(" + varying, StringComparison.OrdinalIgnoreCase)));
    }
}
