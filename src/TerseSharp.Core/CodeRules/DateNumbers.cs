using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DateNumbers
{
    public static double? ValueOf(ExpressionSyntax expression, RuleContext context) =>
        Number(context.Model is null ? Literal(expression) : context.ConstantOf(expression).Value);

    public static string Negated(ExpressionSyntax expression) => "-" + Term(expression);

    public static string Term(ExpressionSyntax expression) =>
        expression is LiteralExpressionSyntax or IdentifierNameSyntax or MemberAccessExpressionSyntax or InvocationExpressionSyntax or ParenthesizedExpressionSyntax
            ? RuleGuards.Shown(expression)
            : "(" + RuleGuards.Shown(expression) + ")";

    private static object? Literal(ExpressionSyntax expression) => (DateReads.Bare(expression) as LiteralExpressionSyntax)?.Token.Value;

    private static double? Number(object? value) => value switch
    {
        int whole => whole,
        long large => large,
        double real => real,
        float single => single,
        decimal exact => (double)exact,
        _ => null,
    };
}
