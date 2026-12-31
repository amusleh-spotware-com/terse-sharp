using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal sealed class LoweredTypes(IReadOnlyCollection<INamedTypeSymbol> types)
{
    private readonly HashSet<ISymbol> wanted = [with(SymbolEqualityComparer.Default), .. types];
    private readonly HashSet<ISymbol> entered = [with(SymbolEqualityComparer.Default), .. types.SelectMany(Outward)];

    public bool Holds(object symbol) => RoslynLowering.Exposed(symbol) switch
    {
        INamespaceSymbol => true,
        INamedTypeSymbol type => entered.Contains(type.OriginalDefinition),
        { ContainingType: { } container } => wanted.Contains(container.OriginalDefinition),
        _ => false,
    };

    private static IEnumerable<ISymbol> Outward(INamedTypeSymbol type)
    {
        for (var outer = type; outer is not null; outer = outer.ContainingType)
            yield return outer;
    }
}
