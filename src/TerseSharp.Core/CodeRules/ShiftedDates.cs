using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ShiftedDates
{
    private static readonly FrozenSet<string> Checks = FrozenSet.Create(StringComparer.Ordinal, "IsLeapYear", "DaysInMonth");

    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [var first, _, _, ..] } creation || ShiftIn(first) is not { } year)
            return [];

        return context.Model is null ? DateHits.Candidate : DateHits.Outside(node, context, Hit(creation, year, context));
    }

    private static BinaryExpressionSyntax? ShiftIn(ArgumentSyntax year) =>
        year.Expression is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression or (int)SyntaxKind.SubtractExpression } shift ? shift : null;

    private static RuleHit? Hit(BaseObjectCreationExpressionSyntax creation, BinaryExpressionSyntax year, RuleContext context)
    {
        if (!DateReads.IsDate(context.TypeOf(creation)) || DateScope.Mentions(creation, Checks))
            return null;

        return KeptDate(creation, context) is { } date && DateReads.Property(year.Left, "Year", context) is { } moved
            ? new($"moves {RuleGuards.Shown(date)} to another year through a constructor, which throws for 29 February", $"{Whole(creation, date, context)}.AddYears({Distance(year, moved.Expression, date)})")
            : null;
    }

    private static ExpressionSyntax? KeptDate(BaseObjectCreationExpressionSyntax creation, RuleContext context) =>
        creation.ArgumentList is { Arguments: [_, var second, var third, ..] }
        && DateReads.Property(second.Expression, "Month", context) is { } month
        && DateReads.Property(third.Expression, "Day", context) is { } day
            ? Shared(month.Expression, day.Expression)
            : null;

    private static ExpressionSyntax? Shared(ExpressionSyntax month, ExpressionSyntax day) => SyntaxFactory.AreEquivalent(month, day) ? day : null;

    private static string Whole(BaseObjectCreationExpressionSyntax creation, ExpressionSyntax date, RuleContext context) =>
        creation.ArgumentList is { Arguments.Count: 3 } && !RuleGuards.IsNamed(context.TypeOf(date), "System.DateOnly")
            ? RuleGuards.Shown(date) + ".Date"
            : RuleGuards.Shown(date);

    private static string Distance(BinaryExpressionSyntax year, ExpressionSyntax moved, ExpressionSyntax date)
    {
        if (!SyntaxFactory.AreEquivalent(moved, date))
            return $"{RuleGuards.Shown(year)} - {RuleGuards.Shown(date)}.Year";

        return year.IsKind(SyntaxKind.AddExpression) ? RuleGuards.Shown(year.Right) : DateNumbers.Negated(year.Right);
    }
}
