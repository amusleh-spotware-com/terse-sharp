using System.Xml.Linq;

namespace TerseSharp.Core;

internal static class XamlGridCells
{
    public const string Row = "Row";

    private const string Definition = "Definition";

    public static IEnumerable<XamlFault> Judge(XamlSite site) => site.Type is "Grid"
        ? XamlMarkup.Content(site.Element).SelectMany(child => new[] { Cell(site.Element, child, Row), Cell(site.Element, child, "Column") }).OfType<XamlFault>()
        : [];

    public static int? IndexOf(XElement child, string axis) =>
        int.TryParse(child.Attribute("Grid." + axis)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var index) ? index : null;

    public static string[]? SizesOf(XElement grid, string axis)
    {
        if (grid.Attribute(axis + Definition + "s") is { } written)
            return written.Value.Contains('{', StringComparison.Ordinal) ? null : written.Value.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries);

        if (XamlMarkup.Member(grid, axis + Definition + "s") is { } listed)
            return Listed(listed, axis);

        return MayGrow(grid) ? null : [];
    }

    private static XamlFault? Cell(XElement grid, XElement child, string axis) =>
        IndexOf(child, axis) is { } index && SizesOf(grid, axis) is { } sizes && index >= Math.Max(sizes.Length, 1)
            ? XamlFault.Place(
                "XAML013",
                child,
                string.Create(CultureInfo.InvariantCulture, $"is in Grid.{axis} {index}, past the last of {Math.Max(sizes.Length, 1)}, so it lands on top of that one"),
                "add the " + axis + Definition + ", or correct the index")
            : null;

    private static string[]? Listed(XElement definitions, string axis) => definitions.Elements().All(size => string.Equals(size.Name.LocalName, axis + Definition, StringComparison.Ordinal))
        ? [.. definitions.Elements().Select(size => size.Attribute(axis is Row ? "Height" : "Width")?.Value ?? "*")]
        : null;

    private static bool MayGrow(XElement grid) => XamlMarkup.NameOf(grid) is not null || grid.Attributes().Any(IsBehavior);

    private static bool IsBehavior(XAttribute attribute) =>
        !attribute.IsNamespaceDeclaration && attribute.Name.NamespaceName.Length > 0 && attribute.Name.LocalName.Contains('.', StringComparison.Ordinal);
}
