using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class OperandSyntax
{
    private const int LineLength = 120;

    public static ExpressionSyntax Stripped(ExpressionSyntax expression) =>
        expression is ParenthesizedExpressionSyntax inner ? Stripped(inner.Expression) : expression;

    public static bool AreSame(ExpressionSyntax left, ExpressionSyntax right) =>
        SyntaxFactory.AreEquivalent(Stripped(left), Stripped(right));

    public static string Primary(ExpressionSyntax expression) =>
        IsLoose(expression) ? "(" + RuleGuards.Shown(expression) + ")" : RuleGuards.Shown(expression);

    private static bool IsLoose(ExpressionSyntax expression) => expression
        is BinaryExpressionSyntax or ConditionalExpressionSyntax or AssignmentExpressionSyntax or IsPatternExpressionSyntax
        or CastExpressionSyntax or PrefixUnaryExpressionSyntax or AwaitExpressionSyntax or RangeExpressionSyntax
        or SwitchExpressionSyntax or WithExpressionSyntax or LambdaExpressionSyntax or QueryExpressionSyntax;

    public static IEnumerable<ExpressionSyntax> Tested(ExpressionSyntax test) => Stripped(test) switch
    {
        BinaryExpressionSyntax comparison => [comparison.Left, comparison.Right],
        IsPatternExpressionSyntax match => [match.Expression],
        _ => [],
    };

    public static string OneLine(SyntaxNode node)
    {
        if (node.DescendantTrivia().Any(static trivia => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia)))
            return RuleGuards.Shown(node);

        var joined = new StringBuilder(LineLength);

        foreach (var line in node.ToString().AsSpan().EnumerateLines())
            Join(joined, line.Trim());

        return joined.Length <= LineLength ? joined.ToString() : joined.ToString(0, LineLength) + "...";
    }

    private static void Join(StringBuilder joined, ReadOnlySpan<char> part)
    {
        if (joined.Length > 0 && part is not ['.', ..])
            joined.Append(' ');

        joined.Append(part);
    }
}
