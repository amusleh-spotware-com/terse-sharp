using Microsoft.CodeAnalysis;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.Core;

internal static class RazorTemplates
{
    private const string ContextName = "Context";
    private const string Template = "Microsoft.AspNetCore.Components.RenderFragment`1";

    public static bool TakesContext(INamedTypeSymbol component, string attribute) =>
        string.Equals(attribute, ContextName, StringComparison.Ordinal) && HasTemplate(component);

    private static bool HasTemplate(INamedTypeSymbol component)
    {
        for (var type = component; type is not null; type = type.BaseType)
        {
            if (type.GetMembers().OfType<IPropertySymbol>().Any(IsTemplate))
                return true;
        }

        return false;
    }

    private static bool IsTemplate(IPropertySymbol property) =>
        property.Type is INamedTypeSymbol type && RuleGuards.FullName(type) is Template && BlazorTypes.Has(property, BlazorTypes.Parameter);
}
