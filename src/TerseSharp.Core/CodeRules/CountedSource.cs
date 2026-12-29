using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class CountedSource
{
    private static readonly string[] Names = ["Count", "Length"];

    public static string? SizeOf(ITypeSymbol? type) => type switch
    {
        null => null,
        IArrayTypeSymbol { Rank: 1 } => "Length",
        _ => Names.FirstOrDefault(name => LevelsOf(type).Any(level => Declares(level, name))),
    };

    private static IEnumerable<ITypeSymbol> LevelsOf(ITypeSymbol type) => type.TypeKind is TypeKind.Interface ? type.AllInterfaces.Prepend(type) : BasesOf(type);

    private static IEnumerable<ITypeSymbol> BasesOf(ITypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
            yield return current;
    }

    private static bool Declares(ITypeSymbol level, string name) => level.GetMembers(name).Any(static member => member is IPropertySymbol
    {
        IsStatic: false,
        DeclaredAccessibility: Accessibility.Public,
        Type.SpecialType: SpecialType.System_Int32,
    });
}
