using System.Xml;
using System.Xml.Linq;

namespace TerseSharp.Core;

public readonly record struct XamlPosition(int Line, int Column);

internal static class XamlScopes
{
    public static XamlPosition OfName(XElement element) => element switch
    {
        _ when IsMauiGroup(element) => PositionOf(element.Parent),
        { Name.LocalName: "VisualState" } when element.Ancestors().FirstOrDefault(IsMauiGroup) is { Parent: { } list } => PositionOf(list.Elements().First(IsMauiGroup)),
        _ => PositionOf(element.Ancestors().FirstOrDefault(OpensNames)),
    };

    public static XamlPosition OfKey(XElement element) => PositionOf(element.Parent);

    private static bool OpensNames(XElement element) => IsMauiGroup(element) || OpensNames(element.Name.LocalName);

    private static bool IsMauiGroup(XElement element) => element.Name.LocalName is "VisualStateGroup"
        && element.Name.NamespaceName is "http://schemas.microsoft.com/dotnet/2021/maui" or "http://schemas.microsoft.com/dotnet/maui/global" or "http://xamarin.com/schemas/2014/forms";

    private static bool OpensNames(string typeName) =>
        typeName is "Style" or "ControlTheme"
        || (typeName.EndsWith("Template", StringComparison.Ordinal) && !typeName.Contains('.', StringComparison.Ordinal));

    private static XamlPosition PositionOf(IXmlLineInfo? element) =>
        element is null ? default : new(element.LineNumber, element.LinePosition);
}
