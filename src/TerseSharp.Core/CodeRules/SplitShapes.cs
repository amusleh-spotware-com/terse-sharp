using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SplitShapes
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.CopyToLook, [SyntaxKind.SimpleMemberAccessExpression], Counted),
        new(PolicyRule.CopyToLook, [SyntaxKind.ElementAccessExpression], Picked),
    ];

    private static ImmutableArray<RuleHit> Counted(SyntaxNode node, RuleContext context)
    {
        if (node is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(Array.Length), Expression: InvocationExpressionSyntax split } || !SplitCall.IsCandidate(split))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        var text = RuleGuards.Shown(SplitCall.TextOf(split));

        return SplitCall.CutsText(split, context) && SplitCall.HasSpanForm(split, "Count", context)
            ? [new("builds every part of " + text + " only to count them", "(" + text + ".AsSpan().Count(" + SplitCall.SeparatorOf(split) + ") + 1)")]
            : [];
    }

    private static ImmutableArray<RuleHit> Picked(SyntaxNode node, RuleContext context)
    {
        if (node is not ElementAccessExpressionSyntax { Expression: InvocationExpressionSyntax split, ArgumentList.Arguments: [{ Expression: var index }] } || !SplitCall.IsCandidate(split) || !IsFixed(index))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return SplitCall.CutsText(split, context) && PartFix(split, index, context) is { } fix
            ? [new("builds every part of " + RuleGuards.Shown(SplitCall.TextOf(split)) + " to use one", fix)]
            : [];
    }

    private static bool IsFixed(ExpressionSyntax index) => index is LiteralExpressionSyntax { Token.Value: int }
        or PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.IndexExpression, Operand: LiteralExpressionSyntax { Token.Value: 1 } };

    private static string? PartFix(InvocationExpressionSyntax split, ExpressionSyntax index, RuleContext context) => index switch
    {
        LiteralExpressionSyntax { Token.Value: int position } when SpanMembers.TakesRanges(context) && SpanMembers.AllowsLocal(split, context) => NumberedPart(split, position),
        PrefixUnaryExpressionSyntax when SplitCall.CutsAtCharacter(split, context) => LastPart(split),
        _ => null,
    };

    private static string NumberedPart(InvocationExpressionSyntax split, int position) => string.Create(
        CultureInfo.InvariantCulture,
        $"var text = {RuleGuards.Shown(SplitCall.TextOf(split))}.AsSpan(); Span<Range> parts = stackalloc Range[{position + 2}]; text.Split(parts, {SplitCall.SeparatorOf(split)}) returns how many parts there are, and text[parts[{position}]] is this one");

    private static string LastPart(InvocationExpressionSyntax split)
    {
        var source = SplitCall.TextOf(split);
        var isRepeatable = RuleGuards.IsRepeatable(source);
        var text = isRepeatable ? RuleGuards.Shown(source) : "text";

        return (isRepeatable ? "" : "var text = " + RuleGuards.Shown(source) + "; ") + text + "[(" + text + ".LastIndexOf(" + SplitCall.SeparatorOf(split) + ") + 1)..]";
    }
}
