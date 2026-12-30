using System.Xml;
using System.Xml.Linq;

namespace TerseSharp.Core;

public readonly record struct XamlPosition(int Line, int Column);

internal static class XamlScopes
{
    public static XamlPosition OfName(XElement element)
    {
        var scope = IsMauiGroup(element) ? element : element.Parent;

        while (scope is not null && !OpensNames(scope))
            scope = scope.Parent;

        return PositionOf(scope);
    }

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
