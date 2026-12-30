using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class MemberContracts
{
    public static IEnumerable<ISymbol> Of(ISymbol member) => member is IMethodSymbol or IPropertySymbol or IEventSymbol && member.ContainingType is { } type
        ? Overridden(member).Concat(Implemented(member, type)).Where(static contract => contract.ContainingType.SpecialType is not SpecialType.System_Object)
        : [];

    private static IEnumerable<ISymbol> Overridden(ISymbol member)
    {
        for (var overridden = Replaced(member); overridden is not null; overridden = Replaced(overridden))
            yield return overridden;
    }

    private static ISymbol? Replaced(ISymbol member) => member switch
    {
        IMethodSymbol method => method.OverriddenMethod,
        IPropertySymbol property => property.OverriddenProperty,
        IEventSymbol declared => declared.OverriddenEvent,
        _ => null,
    };

    private static IEnumerable<ISymbol> Implemented(ISymbol member, INamedTypeSymbol type) => type.AllInterfaces
        .SelectMany(static contract => contract.GetMembers())
        .Where(contract => SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(contract), member));
}
