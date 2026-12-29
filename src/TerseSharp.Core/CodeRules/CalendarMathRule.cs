using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core.CodeRules;

internal static class CalendarMathRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.CalendarMath, [SyntaxKind.DivideExpression], DayDivisions.Judge),
        new(PolicyRule.CalendarMath, [SyntaxKind.SubtractExpression], YearDifferences.Judge),
        new(PolicyRule.CalendarMath, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], ShiftedDates.Judge),
        new(PolicyRule.CalendarMath, [SyntaxKind.InvocationExpression], YearsInDays.Judge),
        new(PolicyRule.CalendarMath, [SyntaxKind.InvocationExpression], ChainedSteps.Judge),
        new(PolicyRule.CalendarMath, [SyntaxKind.SimpleAssignmentExpression], RepeatedSteps.Judge),
    ];
}
