using System.Collections.Frozen;
using System.Xml.Linq;

namespace TerseSharp.Core;

internal static class XamlDetachedBindings
{
    private const string Id = "XAML008";

    private static readonly FrozenSet<string> NeverInAPopup = FrozenSet.Create(
        StringComparer.Ordinal,
        "Window", "UserControl", "Page", "DataGrid", "ListBox", "ListView", "TreeView", "TabControl");

    public static IEnumerable<XamlFault> Judge(XamlSite site) => XamlMarkup.Properties(site.Element)
        .Select(target => Fault(site.Element, target))
        .OfType<XamlFault>();

    public static bool IsColumn(XElement element) =>
        element.Name.LocalName.StartsWith("DataGrid", StringComparison.Ordinal) && element.Name.LocalName.EndsWith("Column", StringComparison.Ordinal);

    private static XamlFault? Fault(XElement element, XAttribute target)
    {
        if (XamlExtension.BindingOf(target) is not { } binding || binding.Arguments.ContainsKey("Source"))
            return null;

        return IsColumn(element) ? OnColumn(target) : InPopup(element, target, binding);
    }

    private static XamlFault? OnColumn(XAttribute target) => target.Name.LocalName is "Header" or "Visibility"
        ? XamlFault.Place(
            Id,
            target,
            "binds " + target.Name.LocalName + ", but a column is in no tree and has no DataContext, so it stays empty",
            "give the binding a Source: {x:Reference name}, or a binding proxy in the resources")
        : null;

    private static XamlFault? InPopup(XElement element, XAttribute target, XamlExtension binding) =>
        element.AncestorsAndSelf().FirstOrDefault(static scope => scope.Name.LocalName is "ContextMenu" or "ToolTip") is { } popup && Sought(popup, binding) is { } sought
            ? XamlFault.Place(
                Id,
                target,
                "binds " + target.Name.LocalName + " to " + sought + " from inside a " + popup.Name.LocalName + ", which is outside that tree, so it stays empty",
                "start at the element it opens on: Path=PlacementTarget.DataContext, RelativeSource={RelativeSource AncestorType=" + popup.Name.LocalName + "}")
            : null;

    private static string? Sought(XElement popup, XamlExtension binding) => binding.Argument("ElementName") is { } name
        ? Named(popup, name)
        : Ancestor(popup, TypeIn(XamlExtension.Parse(binding.Argument("RelativeSource"))?.Argument("AncestorType")));

    private static string? Named(XElement popup, string name) =>
        popup.DescendantsAndSelf().Any(element => string.Equals(XamlMarkup.NameOf(element), name, StringComparison.Ordinal)) ? null : "ElementName=" + name;

    private static string? Ancestor(XElement popup, string? type) =>
        type is not null && NeverInAPopup.Contains(type) && !popup.DescendantsAndSelf().Any(element => string.Equals(element.Name.LocalName, type, StringComparison.Ordinal))
            ? "AncestorType=" + type
            : null;

    private static string? TypeIn(string? written) => XamlExtension.Parse(written) is { } extension ? extension.Positional : written;
}
