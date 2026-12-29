using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal sealed record DerivationMap(ILookup<string, INamedTypeSymbol> Children, FrozenSet<string> Constraints)
{
    private static readonly ConditionalWeakTable<Compilation, DerivationMap> Maps = [];

    public static DerivationMap For(Compilation compilation) => Maps.GetValue(compilation, Built);

    public bool Extends(string name) => Children.Contains(name) || Constraints.Contains(name);

    private static DerivationMap Built(Compilation compilation)
    {
        INamedTypeSymbol[] types = [.. Types(compilation.Assembly.GlobalNamespace)];

        return new(types.ToLookup(BaseName, StringComparer.Ordinal), types.SelectMany(Constraining).ToFrozenSet(StringComparer.Ordinal));
    }

    private static IEnumerable<INamedTypeSymbol> Types(INamespaceOrTypeSymbol scope)
    {
        var declared = scope.GetTypeMembers().SelectMany(static type => Types(type).Prepend(type));

        return scope is INamespaceSymbol space
            ? declared.Concat(space.GetNamespaceMembers().SelectMany(static inner => Types(inner)))
            : declared;
    }

    private static string BaseName(INamedTypeSymbol type) =>
        type.BaseType is { SpecialType: SpecialType.None } parent ? RuleGuards.FullName(parent.OriginalDefinition) : "";

    private static IEnumerable<string> Constraining(INamedTypeSymbol type) => type.GetMembers()
        .OfType<IMethodSymbol>()
        .SelectMany(static method => method.TypeParameters)
        .Concat(type.TypeParameters)
        .SelectMany(static parameter => parameter.ConstraintTypes)
        .OfType<INamedTypeSymbol>()
        .Select(static constraint => RuleGuards.FullName(constraint.OriginalDefinition));
}
