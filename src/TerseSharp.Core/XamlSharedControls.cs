using System.Collections.Frozen;
using System.Xml.Linq;

namespace TerseSharp.Core;

internal static class XamlSharedControls
{
    public const string Id = "XAML012";

    private static readonly FrozenSet<string> Controls = FrozenSet.Create(
        StringComparer.Ordinal,
        "Button", "ToggleButton", "TextBlock", "TextBox", "Label", "CheckBox", "RadioButton", "ComboBox", "ListBox", "Image", "Border", "Grid", "StackPanel", "DockPanel", "WrapPanel",
        "UniformGrid", "Canvas", "Viewbox", "Path", "PathIcon", "Rectangle", "Ellipse", "Line", "Polygon", "Polyline", "ProgressBar", "Slider", "ContentControl", "ItemsControl");

    public static IEnumerable<XamlFault> Judge(XamlSite site) => (XamlSharedSetters.Fault(site) ?? Reused(site)) is { } fault ? [fault] : [];

    public static bool IsControl(XElement element) => XamlMarkup.IsFramework(element) && Controls.Contains(element.Name.LocalName);

    public static bool IsShared(XElement resource) => resource.Attribute(XamlMarkup.Language + "Shared") is not { Value: "False" or "false" };

    private static XamlFault? Reused(XamlSite site) => IsControl(site.Element) && IsShared(site.Element) && UsesOf(site) is > 1 and var uses
        ? XamlFault.Place(
            Id,
            site.Element,
            string.Create(CultureInfo.InvariantCulture, $"is one resource '{XamlMarkup.KeyOf(site.Element)}' placed in {uses} parents, and a control has one"),
            site.Page.Dialect is XamlPage.Avalonia ? "make the resource a DataTemplate or a geometry" : "add x:Shared=\"False\" to the resource")
        : null;

    private static int UsesOf(XamlSite site) => XamlMarkup.KeyOf(site.Element) is { } key
        ? site.Page.Elements.SelectMany(XamlMarkup.Properties).Count(target => Places(target, key))
        : 0;

    private static bool Places(XAttribute target, string key) =>
        target.Name.LocalName is "Content" or "Child" or "Header" or "Icon"
        && XamlExtension.Parse(target.Value) is { Name: "StaticResource" or "DynamicResource", Positional: { } used }
        && string.Equals(used, key, StringComparison.Ordinal);
}

internal static class XamlSharedSetters
{
    public static XamlFault? Fault(XamlSite site) => IsReachingMany(site) && ValueOf(site.Element) is { } control
        ? XamlFault.Place(
            XamlSharedControls.Id,
            site.Element,
            "gives every element of the style the same " + control.Name.LocalName + ", and a control has one parent",
            Remedy(site.Page.Dialect, control.Name.LocalName))
        : null;

    private static string Remedy(string dialect, string control) => dialect is XamlPage.Avalonia
        ? "wrap the " + control + " in a <Template>"
        : "set the matching template property to a DataTemplate that holds the " + control;

    private static XElement? ValueOf(XElement setter) =>
        (XamlMarkup.Member(setter, "Value")?.Elements() ?? XamlMarkup.Content(setter)).FirstOrDefault(XamlSharedControls.IsControl);

    private static bool IsReachingMany(XamlSite site) => IsControlSetter(site) && (site.Page.Dialect is XamlPage.Avalonia || IsInSharedStyle(site.Element));

    private static bool IsControlSetter(XamlSite site) => site.Type is "Setter" && site.Element.Attribute("Property") is { } property && !IsPopup(property.Value);

    private static bool IsPopup(string property) => property.Contains("ToolTip", StringComparison.Ordinal) || property.Contains("Context", StringComparison.Ordinal);

    private static bool IsInSharedStyle(XElement setter) =>
        setter.Ancestors().FirstOrDefault(static scope => scope.Name.LocalName is "Style") is { Parent: { } holder } style
        && XamlSharedControls.IsShared(style)
        && !holder.Name.LocalName.EndsWith(".Style", StringComparison.Ordinal);
}
