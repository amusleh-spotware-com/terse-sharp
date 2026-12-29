using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class WeekNumbers
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [var date, var rule, var first] } call || StringCalls.NameOf(call) is not nameof(Calendar.GetWeekOfYear))
            return [];

        if (context.Model is null)
            return DateHits.Candidate;

        return CountsIsoWeeks(rule, first, context) && IsReplaceable(call, context)
            ? DateHits.Outside(node, context, new("counts ISO weeks with GetWeekOfYear, which gives week 53 to days of week 1", $"ISOWeek.GetWeekOfYear({RuleGuards.Shown(date)})"))
            : [];
    }

    private static bool CountsIsoWeeks(ArgumentSyntax rule, ArgumentSyntax first, RuleContext context) =>
        context.ConstantOf(rule.Expression).Value is (int)CalendarWeekRule.FirstFourDayWeek && context.ConstantOf(first.Expression).Value is (int)DayOfWeek.Monday;

    private static bool IsReplaceable(InvocationExpressionSyntax call, RuleContext context) =>
        RuleGuards.IsOrDerivesFrom(context.SymbolOf(call)?.ContainingType, "System.Globalization.Calendar") && context.Resolves("System.Globalization.ISOWeek");
}
