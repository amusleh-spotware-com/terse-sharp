using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DayDivisions
{
    private const string Years = "years";

    private const string Months = "months";

    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not BinaryExpressionSyntax division)
            return [];

        if (context.Model is null)
            return MayCount(division.Right, context) ? DateHits.Candidate : [];

        return DateHits.Outside(node, context, Hit(division, context));
    }

    private static bool MayCount(ExpressionSyntax divisor, RuleContext context) =>
        divisor is IdentifierNameSyntax or MemberAccessExpressionSyntax || UnitOf(divisor, context) is not null;

    private static RuleHit? Hit(BinaryExpressionSyntax division, RuleContext context) =>
        UnitOf(division.Right, context) is { } unit && DateDistance.OfDays(division.Left, context) is { } distance
            ? new($"counts {unit} as the days from {distance.From} to {distance.To} divided by {RuleGuards.Shown(division.Right)}", unit is Years ? distance.InYears : distance.InMonths)
            : null;

    private static string? UnitOf(ExpressionSyntax divisor, RuleContext context) => DateNumbers.ValueOf(divisor, context) switch
    {
        365 or 365.25 or 365.2425 or 366 => Years,
        30 or 31 => Months,
        _ => null,
    };
}
