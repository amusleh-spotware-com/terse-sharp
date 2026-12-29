using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class YearDifferences
{
    private static readonly FrozenSet<string> Corrections = FrozenSet.Create(StringComparer.Ordinal, "AddYears", "AddMonths", "Month", "DayOfYear");

    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not BinaryExpressionSyntax difference || DateDistance.OfMembers(difference, "Year", context) is not { } distance || CountsCalendarYears(difference))
            return [];

        return context.Model is null ? DateHits.Candidate : DateHits.Outside(node, context, Hit(distance));
    }

    private static RuleHit Hit(DateDistance distance) =>
        new($"takes {distance.To}.Year - {distance.From}.Year for the years between the dates", distance.InYears) { Advisory = true };

    private static bool CountsCalendarYears(BinaryExpressionSyntax difference) =>
        IsIndex(difference) || IsTestedAgainstZero(difference) || DateScope.Mentions(difference, Corrections);

    private static bool IsIndex(BinaryExpressionSyntax difference) =>
        difference.Ancestors().TakeWhile(static outer => outer is not StatementSyntax).Any(static outer => outer is BracketedArgumentListSyntax);

    private static bool IsTestedAgainstZero(BinaryExpressionSyntax difference) =>
        Outermost(difference).Parent is BinaryExpressionSyntax { Right: LiteralExpressionSyntax { Token.Value: 0 } };

    private static SyntaxNode Outermost(SyntaxNode node) => node.Parent is ParenthesizedExpressionSyntax outer ? Outermost(outer) : node;
}
