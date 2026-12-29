using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class WrappedBounds
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SuspiciousCode, [SyntaxKind.CastExpression], Wrapped),
    ];

    private static ImmutableArray<RuleHit> Wrapped(SyntaxNode node, RuleContext context)
    {
        if (node is not CastExpressionSyntax cast || Gap(cast) is not { } gap || !IsLoopBound(cast))
            return [];

        if (IsGuarded(gap) || (context.Model is not null && !IsSignedVariable(gap, context)))
            return [];

        var condition = RuleGuards.Shown(gap.Left) + " < " + RuleGuards.Shown(gap.Right);

        return [new(RuleGuards.Shown(cast) + " wraps to a huge bound when " + condition, "leave before the loop when " + condition)];
    }

    private static BinaryExpressionSyntax? Gap(CastExpressionSyntax cast) =>
        IsUnsigned(cast.Type) && ValueShapes.Bare(cast.Expression) is BinaryExpressionSyntax gap && IsGap(gap) ? gap : null;

    private static bool IsUnsigned(TypeSyntax type) =>
        type is PredefinedTypeSyntax { Keyword.RawKind: (int)SyntaxKind.UIntKeyword or (int)SyntaxKind.ULongKeyword };

    private static bool IsGap(BinaryExpressionSyntax gap) =>
        gap.IsKind(SyntaxKind.SubtractExpression) && !gap.Right.IsKind(SyntaxKind.CharacterLiteralExpression);

    private static bool IsLoopBound(CastExpressionSyntax cast)
    {
        var bound = ValueShapes.Outermost(cast);

        return bound.Parent is BinaryExpressionSyntax test && UpperSide(test) == bound && test.Ancestors().Any(ancestor => ConditionOf(ancestor)?.Span.Contains(test.Span) is true);
    }

    private static ExpressionSyntax? UpperSide(BinaryExpressionSyntax test) => test.Kind() switch
    {
        SyntaxKind.LessThanExpression or SyntaxKind.LessThanOrEqualExpression => test.Right,
        SyntaxKind.GreaterThanExpression or SyntaxKind.GreaterThanOrEqualExpression => test.Left,
        _ => null,
    };

    private static ExpressionSyntax? ConditionOf(SyntaxNode loop) => loop switch
    {
        ForStatementSyntax counted => counted.Condition,
        WhileStatementSyntax repeated => repeated.Condition,
        _ => null,
    };

    private static bool IsGuarded(BinaryExpressionSyntax gap) => ValueShapes.MemberOf(gap)
        .DescendantNodes()
        .OfType<BinaryExpressionSyntax>()
        .Where(NumberRanges.IsOrdering)
        .Any(test => Compares(test.Left, test.Right, gap) || Compares(test.Right, test.Left, gap));

    private static bool Compares(ExpressionSyntax first, ExpressionSyntax second, BinaryExpressionSyntax gap) =>
        ValueShapes.Same(first, gap.Left) && ValueShapes.Same(second, gap.Right);

    private static bool IsSignedVariable(BinaryExpressionSyntax gap, RuleContext context) =>
        context.TypeOf(gap) is { SpecialType: SpecialType.System_Int32 or SpecialType.System_Int64 } && !context.ConstantOf(gap).HasValue;
}
