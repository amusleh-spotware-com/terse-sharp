using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal readonly record struct DateDistance(ExpressionSyntax Start, ExpressionSyntax End)
{
    public string From => DateReads.Named(Start, "start");

    public string To => DateReads.Named(End, "end");

    public string InYears => $"var years = {To}.Year - {From}.Year; if ({To} < {From}.AddYears(years)) years--";

    public string InMonths => $"var months = ({To}.Year - {From}.Year) * 12 + {To}.Month - {From}.Month; if ({To} < {From}.AddMonths(months)) months--";

    public static DateDistance? OfDays(ExpressionSyntax days, RuleContext context) => DateReads.Origin(days, context) switch
    {
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "TotalDays" or "Days" } access => Between(DateReads.Origin(access.Expression, context), context),
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.SubtractExpression } numbers => OfMembers(numbers, "DayNumber", context),
        _ => null,
    };

    public static DateDistance? OfMembers(BinaryExpressionSyntax difference, string member, RuleContext context) =>
        DateReads.Property(difference.Left, member, context) is { } end && DateReads.Property(difference.Right, member, context) is { } start
            ? new(start.Expression, end.Expression)
            : null;

    private static DateDistance? Between(ExpressionSyntax span, RuleContext context) => span switch
    {
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.SubtractExpression } difference => OfDates(difference.Right, difference.Left, context),
        InvocationExpressionSyntax { ArgumentList.Arguments: [var start], Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Subtract" } access } => OfDates(start.Expression, access.Expression, context),
        _ => null,
    };

    private static DateDistance? OfDates(ExpressionSyntax start, ExpressionSyntax end, RuleContext context) =>
        DateReads.IsDate(context.TypeOf(start)) && DateReads.IsDate(context.TypeOf(end)) ? new(start, end) : null;
}
