using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.Core;

internal static class XamlUnboundedLists
{
    public static IEnumerable<XamlFault> Judge(XamlSite site) => IsBoundList(site) && Endless(site.Element) is { } cause
        ? [XamlFault.Place(
            "XAML015",
            site.Element,
            "is bound to ItemsSource in " + cause + ", which gives it endless height, so it builds every item",
            "put it in a * row of a Grid, or give it a MaxHeight") with { Advisory = true }]
        : [];

    private static bool IsBoundList(XamlSite site) =>
        site.Type is "ListBox" or "ListView" or "DataGrid" && site.Element.Attribute("ItemsSource") is not null && !ChoseItsPanel(site.Element);

    private static bool ChoseItsPanel(XElement list) =>
        XamlMarkup.Member(list, "ItemsPanel") is not null || XamlMarkup.Properties(list).Any(static property => property.Name.LocalName.EndsWith(".IsVirtualizing", StringComparison.Ordinal));

    private static string? Endless(XElement list)
    {
        for (var child = list; child.Parent is { } parent && !IsLimited(child); child = parent)
        {
            if (CauseOf(parent, child) is { } cause)
                return cause;

            if (!PassesHeightOn(parent))
                return null;
        }

        return null;
    }

    private static bool IsLimited(XElement element) => element.Attribute("Height") is not null || element.Attribute("MaxHeight") is not null;

    private static bool PassesHeightOn(XElement parent) =>
        IsPlain(parent) && parent.Name.LocalName is "Border" or "Grid" or "DockPanel" or "GroupBox" or "StackPanel";

    private static bool IsPlain(XElement parent) => XamlMarkup.IsFramework(parent) && parent.Attribute("Style") is null;

    private static string? CauseOf(XElement parent, XElement child) => parent.Name.LocalName switch
    {
        _ when !IsPlain(parent) => null,
        "StackPanel" when parent.Attribute("Orientation") is null or { Value: "Vertical" } => "a StackPanel",
        "ScrollViewer" when parent.Attribute("VerticalScrollBarVisibility") is null or { Value: "Auto" or "Visible" or "Hidden" } => "a ScrollViewer",
        "Grid" when RowOf(parent, child) is "Auto" => "an Auto row",
        _ => null,
    };

    private static string? RowOf(XElement grid, XElement child) =>
        child.Attribute("Grid.RowSpan") is null && XamlGridCells.SizesOf(grid, XamlGridCells.Row) is { Length: > 0 } sizes
            ? sizes[Math.Min(XamlGridCells.IndexOf(child, XamlGridCells.Row) ?? 0, sizes.Length - 1)]
            : null;
}

internal static class XamlUnwrappedText
{
    public static IEnumerable<XamlFault> Judge(XamlSite site) => IsWrapping(site) && IsUnsized(site.Element) && IsInARow(site.Element.Parent)
        ? [XamlFault.Place(
            "XAML016",
            site.Element,
            "asks to wrap in a horizontal StackPanel, which gives it endless width, so it runs off the edge",
            "use a Grid with a * column or a DockPanel, or set MaxWidth") with { Advisory = true }]
        : [];

    private static bool IsWrapping(XamlSite site) =>
        site.Type is "TextBlock" or "TextBox" && site.Element.Attribute("TextWrapping") is { Value: "Wrap" or "WrapWithOverflow" };

    private static bool IsUnsized(XElement text) => text.Attribute("Width") is null && text.Attribute("MaxWidth") is null;

    private static bool IsInARow(XElement? parent) =>
        parent is { Name.LocalName: "StackPanel" } && XamlMarkup.IsFramework(parent) && parent.Attribute("Orientation") is { Value: "Horizontal" };
}

internal static class XamlOneTimeBinds
{
    public static IEnumerable<XamlFault> Judge(XamlSite site) => SetsAMode(site.Element)
        ? []
        : XamlMarkup.Properties(site.Element).Select(target => Fault(site, target)).OfType<XamlFault>();

    private static bool SetsAMode(XElement element) => element.AncestorsAndSelf().Any(static scope => scope.Attribute(XamlMarkup.Language + "DefaultBindMode") is not null);

    private static XamlFault? Fault(XamlSite site, XAttribute target) =>
        XamlExtension.Parse(target.Value) is { Name: "x:Bind" } bind && bind.Argument("Mode") is null && Changing(site, bind) is { } property
            ? XamlFault.Place(
                "XAML017",
                target,
                "reads " + property.ContainingType.Name + "." + property.Name + " once, because x:Bind is OneTime unless it says otherwise",
                "add Mode=OneWay, or Mode=OneTime when once is meant") with
            { Advisory = true }
            : null;

    private static IPropertySymbol? Changing(XamlSite site, XamlExtension bind) =>
        XamlTypes.Property(SourceOf(site), bind.Path) is { SetMethod.IsInitOnly: false } property && RuleGuards.IsOrDerivesFrom(property.ContainingType, "System.ComponentModel.INotifyPropertyChanged")
            ? property
            : null;

    private static INamedTypeSymbol? SourceOf(XamlSite site) => site.Element.Ancestors().FirstOrDefault(XamlMarkup.IsTemplate) is { } template
        ? ItemOf(site.Page, template)
        : OwnerOf(site);

    private static INamedTypeSymbol? ItemOf(XamlPage page, XElement template) =>
        template.Attribute(XamlMarkup.Language + "DataType") is { } declared ? page.Types?.Named(declared.Value, template) : null;

    private static INamedTypeSymbol? OwnerOf(XamlSite site) =>
        site.Element.Document?.Root?.Attribute(XamlMarkup.Language + "Class") is { } owner ? site.Page.Types?.Find(owner.Value) : null;
}

internal static class XamlUnnamedButtons
{
    private static readonly string[] Naming =
        ["AutomationProperties.Name", "AutomationProperties.LabeledBy", "ToolTip", "ToolTip.Tip", "Style", "Theme", "Template", "ContentTemplate"];

    public static IEnumerable<XamlFault> Judge(XamlSite site) => IsButton(site) && !MayHaveAName(site.Element) && ShowsAnIcon(site.Element)
        ? [XamlFault.Place(
            "XAML018",
            site.Element,
            "shows only an icon and has no accessible name, so a screen reader just says button",
            "add AutomationProperties.Name") with { Advisory = true }]
        : [];

    private static bool IsButton(XamlSite site) => site.Type is "Button" or "ToggleButton" && !site.Element.Ancestors().Any(static scope => scope.Name.LocalName is "ControlTemplate");

    private static bool MayHaveAName(XElement button) =>
        button.Attribute(XamlMarkup.Language + "Uid") is not null || Array.Exists(Naming, name => Sets(button, name)) || button.Descendants().Any(static part => Sets(part, Naming[0]));

    private static bool Sets(XElement element, string property) => element.Attribute(property) is not null || XamlMarkup.Member(element, property) is not null;

    private static bool ShowsAnIcon(XElement button) => button.Attribute("Content") is { } text
        ? IsGlyph(text.Value)
        : (XamlMarkup.Member(button, "Content")?.Elements() ?? XamlMarkup.Content(button)).ToArray() is [var only] && IsIcon(only);

    private static bool IsIcon(XElement element) => element.Name.LocalName switch
    {
        _ when !XamlMarkup.IsFramework(element) => false,
        "Path" or "PathIcon" or "Image" => true,
        "TextBlock" => IsGlyph(element.Attribute("Text")?.Value),
        "Viewbox" or "Border" => XamlMarkup.Content(element).ToArray() is [var only] && IsIcon(only),
        _ => false,
    };

    private static bool IsGlyph(string? text) => text is { Length: > 0 } && !text.AsSpan().ContainsAnyExceptInRange('\uE000', '\uF8FF');
}
