using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class MixedClocks
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not BinaryExpressionSyntax pair || !DateClock.MayRead(pair.Left) || !DateClock.MayRead(pair.Right))
            return [];

        return context.Model is null ? DateHits.Candidate : DateHits.Outside(node, context, Hit(pair, context));
    }

    private static RuleHit? Hit(BinaryExpressionSyntax pair, RuleContext context) => (DateClock.KindOf(pair.Left, context), DateClock.KindOf(pair.Right, context)) switch
    {
        (ClockKind.Local, ClockKind.Utc) => new(Mixed(pair.Left, pair.Right), $"{DateClock.Swapped(pair.Left)} {pair.OperatorToken.Text} {RuleGuards.Shown(pair.Right)}"),
        (ClockKind.Utc, ClockKind.Local) => new(Mixed(pair.Right, pair.Left), $"{RuleGuards.Shown(pair.Left)} {pair.OperatorToken.Text} {DateClock.Swapped(pair.Right)}"),
        _ => null,
    };

    private static string Mixed(ExpressionSyntax local, ExpressionSyntax utc) =>
        $"mixes {RuleGuards.Shown(local)} in local time with {RuleGuards.Shown(utc)} in UTC";
}
