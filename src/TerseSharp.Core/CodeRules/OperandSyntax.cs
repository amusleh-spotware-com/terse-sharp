using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class OperandSyntax
{
    public static ExpressionSyntax Stripped(ExpressionSyntax expression) =>
        expression is ParenthesizedExpressionSyntax inner ? Stripped(inner.Expression) : expression;

    public static bool AreSame(ExpressionSyntax left, ExpressionSyntax right) =>
        SyntaxFactory.AreEquivalent(Stripped(left), Stripped(right));

    public static IEnumerable<ExpressionSyntax> Tested(ExpressionSyntax test) => Stripped(test) switch
    {
        BinaryExpressionSyntax comparison => [comparison.Left, comparison.Right],
        IsPatternExpressionSyntax match => [match.Expression],
        _ => [],
    };
}
