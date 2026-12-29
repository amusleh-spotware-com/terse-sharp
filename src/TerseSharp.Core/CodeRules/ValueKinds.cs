using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class ValueKinds
{
    public static ITypeSymbol? Unwrapped(ITypeSymbol? type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments: [var inner] } ? inner : type;

    public static bool IsInteger(ITypeSymbol? type) => type is { SpecialType: >= SpecialType.System_SByte and <= SpecialType.System_UInt64 };

    public static bool IsSystem(ISymbol symbol) =>
        symbol.ContainingNamespace?.ToDisplayString() is { } space && (space is "System" || space.StartsWith("System.", StringComparison.Ordinal));
}
