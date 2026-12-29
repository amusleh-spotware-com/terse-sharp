using System.Xml;
using System.Xml.Linq;

namespace TerseSharp.Core;

public readonly record struct XamlPosition(int Line, int Column);

internal static class XamlScopes
{
    public static XamlPosition OfName(XElement element)
    {
        var scope = element.Parent;

        while (scope is not null && !OpensNames(scope.Name.LocalName))
            scope = scope.Parent;

        return PositionOf(scope);
    }

    public static XamlPosition OfKey(XElement element) => PositionOf(element.Parent);

    private static bool OpensNames(string typeName) =>
        typeName is "Style" or "ControlTheme"
        || (typeName.EndsWith("Template", StringComparison.Ordinal) && !typeName.Contains('.', StringComparison.Ordinal));

    private static XamlPosition PositionOf(IXmlLineInfo? element) =>
        element is null ? default : new(element.LineNumber, element.LinePosition);
}
