using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class PatternConstant
{
    public static bool IsCustom(BinaryExpressionSyntax comparison, RuleContext context) =>
        context.SymbolOf(comparison) is IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator, IsImplicitlyDeclared: false, ContainingType.SpecialType: SpecialType.None };

    public static bool Fits(ExpressionSyntax constant, ExpressionSyntax operand, RuleContext context)
    {
        if (constant.IsKind(SyntaxKind.DefaultLiteralExpression) || context.ConstantOf(operand).HasValue)
            return false;

        return context.ConstantOf(constant) is { HasValue: true, Value: not (double.NaN or float.NaN) } known
            && context.TypeOf(operand) is { } type
            && (known.Value is null ? CanBeNull(type) : Converts(constant, Underlying(type), context));
    }

    public static bool IsNullable(ITypeSymbol? type) =>
        type is { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };

    private static bool CanBeNull(ITypeSymbol type) =>
        IsNullable(type) || type is { IsValueType: false, TypeKind: not (TypeKind.Pointer or TypeKind.FunctionPointer or TypeKind.Dynamic) };

    private static ITypeSymbol Underlying(ITypeSymbol type) =>
        IsNullable(type) && type is INamedTypeSymbol { TypeArguments: [var inner] } ? inner : type;

    private static bool Converts(ExpressionSyntax constant, ITypeSymbol type, RuleContext context) =>
        type is { TypeKind: TypeKind.Enum } or { SpecialType: >= SpecialType.System_Boolean and <= SpecialType.System_String }
        && context.Model is { } model
        && model.ClassifyConversion(constant, type).IsImplicit;
}
