using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class MemberContracts
{
    public static bool IsFixed(ISymbol member) => member.IsOverride || Implements(member, static _ => true);

    public static bool NeedsSetter(ISymbol member) =>
        member.IsOverride || Implements(member, static required => required is IPropertySymbol { SetMethod.IsInitOnly: false });

    public static ImmutableArray<ISymbol> Changing(INamedTypeSymbol type) =>
        [.. type.GetMembers().OfType<IFieldSymbol>().Where(static field => field is { IsStatic: false, IsReadOnly: false }).Select(Declared).OfType<ISymbol>()];

    private static ISymbol? Declared(IFieldSymbol field) => field.AssociatedSymbol switch
    {
        null => field.CanBeReferencedByName ? field : null,
        IPropertySymbol { SetMethod.IsInitOnly: false } property => property,
        _ => null,
    };

    private static bool Implements(ISymbol member, Func<ISymbol, bool> counts) => member.ContainingType is { TypeKind: not TypeKind.Interface } owner
        && owner.AllInterfaces
            .SelectMany(static contract => contract.GetMembers())
            .Where(counts)
            .Any(required => SymbolEqualityComparer.Default.Equals(owner.FindImplementationForInterfaceMember(required), member));
}
