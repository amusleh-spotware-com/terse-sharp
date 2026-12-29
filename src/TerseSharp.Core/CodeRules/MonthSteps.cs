using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class MonthSteps
{
    public const string Years = "AddYears";

    public const string Months = "AddMonths";

    private const int ShortestMonth = 28;

    public static bool IsStep(InvocationExpressionSyntax call) =>
        call.ArgumentList.Arguments.Count is 1 && StringCalls.NameOf(call) is Months or Years;

    public static bool KeepsItsDay(ExpressionSyntax start, RuleContext context) =>
        DateReads.Origin(start, context) is BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [_, _, var day, ..] }
        && DateNumbers.ValueOf(day.Expression, context) is <= ShortestMonth;
}
