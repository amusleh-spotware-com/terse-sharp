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
        LiteralExpressionSyntax { Token.Value: 0 } when context.Compiles(LanguageFeature.RelationalPattern) => FirstPart(split, context),
        LiteralExpressionSyntax { Token.Value: int position } when SpanMembers.TakesRanges(context) && SpanMembers.AllowsLocal(split, context) => NumberedPart(split, position),
        PrefixUnaryExpressionSyntax when SplitCall.CutsAtCharacter(split, context) => LastPart(split, context),
        _ => null,
    };

    private const string Ranges = "System.Range";

    private static string NumberedPart(InvocationExpressionSyntax split, int position)
    {
        var span = FreeName.Near(split, "span");
        var parts = FreeName.Near(split, "parts");

        return string.Create(
            CultureInfo.InvariantCulture,
            $"var {span} = {SplitCall.WrittenText(split)}.AsSpan(); Span<Range> {parts} = stackalloc Range[{position + 2}]; {span}.Split({parts}, {SplitCall.SeparatorOf(split)}) returns how many parts there are, and {span}[{parts}[{position}]] is this one");
    }

    private static string FirstPart(InvocationExpressionSyntax split, RuleContext context)
    {
        var text = SubjectOf(split);
        var cut = FreeName.Near(split, "cut");
        var comparison = SplitCall.CutsAtCharacter(split, context) ? "" : ", StringComparison.Ordinal";
        var first = text + (context.Resolves(Ranges) ? "[.." + cut + "]" : ".Substring(0, " + cut + ")");

        return Opening(split) + "(" + text + ".IndexOf(" + SplitCall.SeparatorOf(split) + comparison + ") is var " + cut + " and >= 0 ? " + first + " : " + text + ")";
    }

    private static string LastPart(InvocationExpressionSyntax split, RuleContext context)
    {
        var text = SubjectOf(split);
        var start = text + ".LastIndexOf(" + SplitCall.SeparatorOf(split) + ") + 1";

        return Opening(split) + text + (context.Resolves(Ranges) ? "[(" + start + ")..]" : ".Substring(" + start + ")");
    }

    private static string Opening(InvocationExpressionSyntax split) =>
        CanRepeat(split) ? "" : "var " + SubjectOf(split) + " = " + SplitCall.WrittenText(split) + "; ";

    private static string SubjectOf(InvocationExpressionSyntax split) => CanRepeat(split) ? SplitCall.WrittenText(split) : FreeName.Near(split, "whole");

    private static bool CanRepeat(InvocationExpressionSyntax split) => SplitCall.WrittenText(split) is not SplitCall.Unwritten && RuleGuards.IsRepeatable(SplitCall.TextOf(split));
}
