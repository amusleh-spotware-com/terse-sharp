using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DigitTestShape
{
    public static CodeRule Rule { get; } = new(PolicyRule.CopyToLook, [SyntaxKind.LogicalAndExpression], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not BinaryExpressionSyntax range || TestedBy(range) is not { } tested)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return IsCharacter(tested, context) && !RuleGuards.IsInQuery(range, context)
            ? [new("tests " + RuleGuards.Shown(tested) + " for a digit with two comparisons", "char.IsAsciiDigit(" + RuleGuards.Shown(tested) + ")")]
            : [];
    }

    public static bool Covers(BinaryExpressionSyntax range, RuleContext context) => TestedBy(range) is { } tested && IsCharacter(tested, context);

    private static bool IsCharacter(ExpressionSyntax tested, RuleContext context) =>
        context.TypeOf(tested) is { SpecialType: SpecialType.System_Char } && context.Resolves("System.Char", nameof(char.IsAsciiDigit));

    private static ExpressionSyntax? TestedBy(BinaryExpressionSyntax range)
    {
        var first = range.Left is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalAndExpression } chain ? chain.Right : range.Left;
        var low = Bounded(first, '0', SyntaxKind.GreaterThanOrEqualExpression, SyntaxKind.LessThanOrEqualExpression);
        var high = Bounded(range.Right, '9', SyntaxKind.LessThanOrEqualExpression, SyntaxKind.GreaterThanOrEqualExpression);

        return low is not null && RuleGuards.IsRepeatable(low) && SyntaxFactory.AreEquivalent(low, high) ? low : null;
    }

    private static ExpressionSyntax? Bounded(ExpressionSyntax test, char bound, SyntaxKind written, SyntaxKind mirrored) => test switch
    {
        BinaryExpressionSyntax comparison when comparison.IsKind(written) && IsLiteral(comparison.Right, bound) => comparison.Left,
        BinaryExpressionSyntax comparison when comparison.IsKind(mirrored) && IsLiteral(comparison.Left, bound) => comparison.Right,
        _ => null,
    };

    private static bool IsLiteral(ExpressionSyntax expression, char bound) => expression is LiteralExpressionSyntax { Token.Value: char value } && value == bound;
}
