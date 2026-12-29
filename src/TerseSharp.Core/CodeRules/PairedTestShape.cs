using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class PairedTestShape
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not BinaryExpressionSyntax pair || OperandSyntax.Stripped(pair.Right) is not BinaryExpressionSyntax second)
            return [];

        var first = Last(pair.Left);

        if (!ShareAnOperand(first, second) || RuleGuards.IsInQuery(node, context))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        if (DigitTestShape.Covers(pair, context))
            return [];

        return (Range(first, second, context) ?? Member(first, second, context)) is { } hit ? [hit] : [];
    }

    private static ExpressionSyntax Last(ExpressionSyntax left) => OperandSyntax.Stripped(left) switch
    {
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalAndExpression } earlier => Last(earlier.Right),
        var alone => alone,
    };

    private static bool ShareAnOperand(ExpressionSyntax first, BinaryExpressionSyntax second) =>
        OperandSyntax.Tested(first).Any(left => OperandSyntax.Tested(second).Any(right => IsOrReads(right, left)));

    private static bool IsOrReads(ExpressionSyntax right, ExpressionSyntax left) =>
        OperandSyntax.AreSame(left, right) || right is MemberAccessExpressionSyntax access && OperandSyntax.AreSame(left, access.Expression);

    private static RuleHit? Range(ExpressionSyntax first, BinaryExpressionSyntax second, RuleContext context)
    {
        if (first is not BinaryExpressionSyntax opening || TestedValue.Compared(opening, context) is not { IsBound: true } low)
            return null;

        return TestedValue.Compared(second, context) is { IsBound: true } high && AreEnds(low, high) && context.Compiles(LanguageFeature.RelationalPattern)
            ? new("tests " + RuleGuards.Shown(low.Operand) + " against its two bounds one at a time", RuleGuards.Shown(low.Operand) + " is " + low.Pattern + " and " + high.Pattern)
            : null;
    }

    private static bool AreEnds(TestedValue low, TestedValue high) =>
        low.Pattern[0] != high.Pattern[0]
        && RuleGuards.IsRepeatable(low.Operand)
        && OperandSyntax.AreSame(low.Operand, high.Operand);

    private static RuleHit? Member(ExpressionSyntax first, BinaryExpressionSyntax second, RuleContext context)
    {
        if (NullTested(first, context) is not { } holder || TestedValue.Compared(second, context) is not { IsBound: false, Operand: MemberAccessExpressionSyntax access } test)
            return null;

        var shown = RuleGuards.Shown(holder);

        return Reads(access, holder, context) && context.Compiles(LanguageFeature.PropertyPattern)
            ? new("tests " + shown + " for null and then " + RuleGuards.Shown(access), shown + " is { " + access.Name.Identifier.Text + ": " + test.Pattern + " }")
            : null;
    }

    private static ExpressionSyntax? NullTested(ExpressionSyntax test, RuleContext context) => test switch
    {
        IsPatternExpressionSyntax { Pattern: UnaryPatternSyntax { Pattern: ConstantPatternSyntax { Expression.RawKind: (int)SyntaxKind.NullLiteralExpression } } } match => match.Expression,
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.NotEqualsExpression, Right.RawKind: (int)SyntaxKind.NullLiteralExpression } straight when !PatternConstant.IsCustom(straight, context) => straight.Left,
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.NotEqualsExpression, Left.RawKind: (int)SyntaxKind.NullLiteralExpression } mirrored when !PatternConstant.IsCustom(mirrored, context) => mirrored.Right,
        _ => null,
    };

    private static bool Reads(MemberAccessExpressionSyntax access, ExpressionSyntax holder, RuleContext context) =>
        access.IsKind(SyntaxKind.SimpleMemberAccessExpression)
        && IsHeld(access, holder, context)
        && context.SymbolOf(access) is IPropertySymbol { IsStatic: false } or IFieldSymbol { IsStatic: false };

    private static bool IsHeld(MemberAccessExpressionSyntax access, ExpressionSyntax holder, RuleContext context) =>
        OperandSyntax.AreSame(access.Expression, holder)
        && RuleGuards.IsRepeatable(holder)
        && !PatternConstant.IsNullable(context.TypeOf(holder));
}
