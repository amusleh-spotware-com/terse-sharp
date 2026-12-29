using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ClockEquality
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not BinaryExpressionSyntax pair || (DateClock.MayRead(pair.Left) && DateClock.MayRead(pair.Right)))
            return [];

        return DateHits.Outside(node, context, Hit(pair.Left, pair.Right, context) ?? Hit(pair.Right, pair.Left, context));
    }

    private static RuleHit? Hit(ExpressionSyntax clock, ExpressionSyntax date, RuleContext context)
    {
        if (!IsClock(clock, context))
            return null;

        var now = RuleGuards.Shown(clock);
        var day = DateNumbers.Term(date);

        return new($"tests {day} and {now} for equality, down to 100 nanoseconds", $"compare a range, {day} <= {now}, or the days, {day}.Date == {now}.Date");
    }

    private static bool IsClock(ExpressionSyntax expression, RuleContext context) =>
        (DateReads.Property(expression, nameof(DateTime.Now), context) ?? DateReads.Property(expression, nameof(DateTime.UtcNow), context)) is not null;
}
