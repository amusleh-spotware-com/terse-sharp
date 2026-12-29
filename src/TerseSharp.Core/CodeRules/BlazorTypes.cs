using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class BlazorTypes
{
    public const string Parameter = "Microsoft.AspNetCore.Components.ParameterAttribute";

    private const string Component = "Microsoft.AspNetCore.Components.ComponentBase";

    public static INamedTypeSymbol? ComponentOf(SyntaxNode node, RuleContext context) =>
        node.FirstAncestorOrSelf<ClassDeclarationSyntax>() is { } declared && context.DeclaredBy(declared) is INamedTypeSymbol type && IsComponent(type)
            ? type
            : null;

    public static bool IsComponent(ITypeSymbol? type) => RuleGuards.IsOrDerivesFrom(type, Component);

    public static bool Has(ISymbol symbol, string attribute) =>
        symbol.GetAttributes().Any(found => RuleGuards.IsOrDerivesFrom(found.AttributeClass, attribute));

    public static IEnumerable<INamedTypeSymbol> Own(INamedTypeSymbol type)
    {
        for (var current = type; current is not null && !RuleGuards.IsNamed(current, Component); current = current.BaseType)
            yield return current;
    }

    public static bool Declares(INamedTypeSymbol component, string member) =>
        Own(component).Any(type => !type.GetMembers(member).IsEmpty);

    public static bool IsFormBound(INamedTypeSymbol component) =>
        PropertiesOf(component).Any(static property => Has(property, "Microsoft.AspNetCore.Components.SupplyParameterFromFormAttribute"));

    public static bool IsRequestBound(INamedTypeSymbol component) => IsFormBound(component)
        || PropertiesOf(component).Any(static property => RuleGuards.IsNamed(property.Type, "Microsoft.AspNetCore.Http.HttpContext"));

    public static bool RunsInBrowser(RuleContext context) =>
        context.References("Microsoft.AspNetCore.Components.WebAssembly.Hosting.WebAssemblyHostBuilder");

    public static IEnumerable<IPropertySymbol> PropertiesOf(INamedTypeSymbol type) =>
        Own(type).SelectMany(static declared => declared.GetMembers().OfType<IPropertySymbol>());
}
