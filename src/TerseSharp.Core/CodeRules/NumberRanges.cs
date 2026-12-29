using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class NumberRanges
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SuspiciousCode, [SyntaxKind.MultiplyExpression], NarrowProduct),
    ];

    public static bool IsOrdering(SyntaxNode? node) => node?.Kind()
        is SyntaxKind.LessThanExpression
        or SyntaxKind.LessThanOrEqualExpression
        or SyntaxKind.GreaterThanExpression
        or SyntaxKind.GreaterThanOrEqualExpression;

    private static ImmutableArray<RuleHit> NarrowProduct(SyntaxNode node, RuleContext context)
    {
        if (node is not BinaryExpressionSyntax product || !IsOrdering(ValueShapes.Outermost(product).Parent) || IsChecked(product, context))
            return [];

        if (context.Model is not null && !CanOverflow(product, context))
            return [];

        var type = context.TypeOf(product) is { SpecialType: SpecialType.System_UInt32 } ? "uint" : "int";
        var shown = RuleGuards.Shown(product);

        return [new(shown + " can overflow " + type + " before it meets the long", "(long)" + ValueShapes.Grouped(product.Left) + " * " + RuleGuards.Shown(product.Right)) { Advisory = true }];
    }

    private static bool IsChecked(BinaryExpressionSyntax product, RuleContext context) =>
        context.Model?.Compilation.Options.CheckOverflow is true
        || product.Ancestors().Any(static ancestor => ancestor.Kind() is SyntaxKind.CheckedExpression or SyntaxKind.CheckedStatement);

    private static bool CanOverflow(BinaryExpressionSyntax product, RuleContext context) =>
        IsWidened(product, context) && IsVariable(product.Left, context) && IsVariable(product.Right, context);

    private static bool IsWidened(BinaryExpressionSyntax product, RuleContext context) =>
        IsWord(context.TypeOf(product))
        && context.ConvertedTypeOf(ValueShapes.Outermost(product)) is { SpecialType: SpecialType.System_Int64 or SpecialType.System_UInt64 }
        && !RuleGuards.IsInQuery(product, context);

    private static bool IsVariable(ExpressionSyntax factor, RuleContext context) => IsWord(context.TypeOf(factor)) && !context.ConstantOf(factor).HasValue;

    private static bool IsWord(ITypeSymbol? type) => type is { SpecialType: SpecialType.System_Int32 or SpecialType.System_UInt32 };
}
