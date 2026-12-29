using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class BaseShape
{
    public static bool IsContract(INamedTypeSymbol type) =>
        type is { IsRecord: false, BaseType.SpecialType: SpecialType.System_Object }
        && Declared(type) is [_, ..] members
        && Array.TrueForAll(members, static member => member is { IsAbstract: true, DeclaredAccessibility: Accessibility.Public or Accessibility.Internal });

    public static bool IsData(INamedTypeSymbol type) => Array.TrueForAll(Declared(type), CarriesData);

    private static ISymbol[] Declared(INamedTypeSymbol type) => [.. type.GetMembers().Where(static member => !member.IsImplicitlyDeclared)];

    private static bool CarriesData(ISymbol member) => member switch
    {
        { IsStatic: true } => true,
        IMethodSymbol method => method.MethodKind is not (MethodKind.Ordinary or MethodKind.ExplicitInterfaceImplementation),
        IPropertySymbol property => property.IsAbstract || TypeFacts.IsStored(property),
        IFieldSymbol field => field.IsReadOnly || field.IsConst,
        _ => member is INamedTypeSymbol,
    };
}
