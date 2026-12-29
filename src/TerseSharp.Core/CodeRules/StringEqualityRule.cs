using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class StringEqualityRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.StringEquality, [SyntaxKind.EqualsExpression, SyntaxKind.NotEqualsExpression], Operator),
        new(PolicyRule.StringEquality, [SyntaxKind.InvocationExpression], Call),
    ];

    private static ImmutableArray<RuleHit> Operator(SyntaxNode node, RuleContext context)
    {
        if (node is not BinaryExpressionSyntax comparison || IsOtherLiteral(comparison.Left) || IsOtherLiteral(comparison.Right))
            return [];

        if (context.Model is not null && !StringOperands.AreCompared(comparison.Left, comparison.Right, context))
            return [];

        var sign = comparison.OperatorToken.ValueText;

        return [new(Measured(sign), CaseFolds.Pair(comparison.Left, comparison.Right, context) is { } folded
            ? FoldFixes.Operator(comparison, folded, context)
            : Rewritten(comparison, Comparison(context)) + Note(sign, Comparison(context)))];
    }

    private static ImmutableArray<RuleHit> Call(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || !string.Equals(StringCalls.NameOf(call), nameof(string.Equals), StringComparison.Ordinal))
            return [];

        if (context.Model is not null && !IsTextEquals(call, context))
            return [];

        return [new(Measured(nameof(string.Equals)), CaseFolds.InCall(call, context) is { } folded
            ? FoldFixes.Call(call, folded, context)
            : StringCalls.With(call, Named(Comparison(context))) + Note(nameof(string.Equals), Comparison(context)))];
    }

    private static bool IsOtherLiteral(ExpressionSyntax operand) => operand is LiteralExpressionSyntax && !operand.IsKind(SyntaxKind.StringLiteralExpression);

    private static bool IsTextEquals(InvocationExpressionSyntax call, RuleContext context) =>
        StringCalls.TakesOnlyText(call, context)
        && StringCalls.Operands(call) is [var left, var right]
        && StringOperands.AreCompared(left, right, context);

    private static string Measured(string comparer) => "compares strings with " + comparer + " and no StringComparison";

    private static string Rewritten(BinaryExpressionSyntax comparison, string rule) =>
        (comparison.IsKind(SyntaxKind.NotEqualsExpression) ? "!" : "")
        + "string.Equals(" + RuleGuards.Shown(comparison.Left) + ", " + RuleGuards.Shown(comparison.Right) + ", " + Named(rule) + ")";

    private static string Named(string rule) => nameof(StringComparison) + "." + rule;

    private static string Note(string comparer, string rule) => rule is nameof(StringComparison.Ordinal)
        ? " - the same answer, " + comparer + " is already ordinal"
        : " - " + comparer + " is ordinal, so the answer can differ";

    private static string Comparison(RuleContext context)
    {
        if (context.Setting(PolicyRule.StringEquality, "comparison") is not { } asked)
            return nameof(StringComparison.Ordinal);

        if (Enum.GetNames<StringComparison>().FirstOrDefault(name => string.Equals(name, asked, StringComparison.OrdinalIgnoreCase)) is { } known)
            return known;

        context.Notes.TryAdd("stringEquality.comparison '" + asked + "' is not a StringComparison - Ordinal is used", 0);

        return nameof(StringComparison.Ordinal);
    }
}
