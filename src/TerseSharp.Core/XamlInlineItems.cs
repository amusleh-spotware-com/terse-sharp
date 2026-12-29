using System.Collections.Frozen;
using System.Xml.Linq;

namespace TerseSharp.Core;

internal static class XamlInlineItems
{
    private const string Source = "ItemsSource";

    private static readonly FrozenSet<string> Lists = FrozenSet.Create(
        StringComparer.Ordinal,
        "ItemsControl", "ListBox", "ListView", "ComboBox", "TreeView", "TreeViewItem", "TabControl", "Menu", "MenuItem", "ContextMenu", "DataGrid", "ToolBar", "StatusBar");

    public static IEnumerable<XamlFault> Judge(XamlSite site) => TakesItems(site) && IsBound(site.Element) && InlineOf(site.Element) is > 0 and var count
        ? [XamlFault.Place("XAML006", site.Element, string.Create(CultureInfo.InvariantCulture, $"has ItemsSource and {count} inline item(s), and that throws"), "keep ItemsSource or the inline items, not both")]
        : [];

    private static bool TakesItems(XamlSite site) => Lists.Contains(site.Type) && site is not { Type: "DataGrid", Page.Dialect: XamlPage.Avalonia };

    private static bool IsBound(XElement list) => list.Attribute(Source) is { Value: not "{x:Null}" } || XamlMarkup.Member(list, Source) is not null;

    private static int InlineOf(XElement list) => XamlMarkup.Content(list).Count() + (XamlMarkup.Member(list, "Items")?.Elements().Count() ?? 0);
}
