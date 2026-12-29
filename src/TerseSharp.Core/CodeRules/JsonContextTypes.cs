using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class JsonContextTypes
{
    private const int Limit = 500;

    public static bool MayHold(INamedTypeSymbol holder, ITypeSymbol wanted)
    {
        var pending = new Queue<ITypeSymbol>(Named(holder.GetAttributes().Where(IsRegistration)));
        HashSet<ITypeSymbol> seen = [with(SymbolEqualityComparer.Default), .. pending];

        if (seen.Count is 0)
            return true;

        while (seen.Count < Limit && pending.TryDequeue(out var type))
        {
            if (SymbolEqualityComparer.Default.Equals(type, wanted))
                return true;

            foreach (var part in Parts(type).Where(seen.Add))
                pending.Enqueue(part);
        }

        return seen.Count >= Limit;
    }

    private static bool IsRegistration(AttributeData attribute) =>
        RuleGuards.IsNamed(attribute.AttributeClass, "System.Text.Json.Serialization.JsonSerializableAttribute");

    private static IEnumerable<ITypeSymbol> Named(IEnumerable<AttributeData> attributes) => attributes
        .SelectMany(static attribute => attribute.ConstructorArguments)
        .Where(static argument => argument.Kind is TypedConstantKind.Type)
        .Select(static argument => argument.Value)
        .OfType<ITypeSymbol>();

    private static IEnumerable<ITypeSymbol> Parts(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => [array.ElementType],
        INamedTypeSymbol named when IsFramework(named) => named.TypeArguments,
        INamedTypeSymbol named => named.TypeArguments.Concat(Stored(named)).Concat(Named(named.GetAttributes())),
        _ => [],
    };

    private static IEnumerable<ITypeSymbol> Stored(INamedTypeSymbol type) => type
        .GetMembers()
        .Select(static member => member switch
        {
            IPropertySymbol property => property.Type,
            IFieldSymbol field => field.Type,
            _ => null,
        })
        .Append(type.BaseType)
        .OfType<ITypeSymbol>();

    private static bool IsFramework(INamedTypeSymbol type) =>
        type.ContainingNamespace?.ToDisplayString() is { } space && (space is "System" || space.StartsWith("System.", StringComparison.Ordinal));
}
