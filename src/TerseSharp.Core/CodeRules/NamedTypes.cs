using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class NamedTypes
{
    private const string AttributeSuffix = "Attribute";

    public static bool IsNamed(INamedTypeSymbol type, string name) =>
        string.Equals(type.Name, name, StringComparison.Ordinal) || RuleGuards.IsNamed(type.OriginalDefinition, name);

    public static bool IsBasedOn(INamedTypeSymbol type, string name) =>
        Bases(type).Concat(type.AllInterfaces).Any(parent => IsNamed(parent, name));

    public static bool IsUnresolved(ISymbol symbol) =>
        symbol is INamedTypeSymbol type && Bases(type).Concat(type.AllInterfaces).Any(static parent => parent.TypeKind is TypeKind.Error);

    public static bool Carries(ISymbol symbol, string attribute) => (symbol is INamedTypeSymbol type ? Bases(type).Prepend(symbol) : [symbol])
        .SelectMany(static carrier => carrier.GetAttributes())
        .Select(static data => data.AttributeClass)
        .OfType<INamedTypeSymbol>()
        .Any(found => IsNamed(found, attribute) || IsNamed(found, attribute + AttributeSuffix));

    private static IEnumerable<INamedTypeSymbol> Bases(INamedTypeSymbol type)
    {
        for (var parent = type.BaseType; parent is not null; parent = parent.BaseType)
            yield return parent;
    }
}
