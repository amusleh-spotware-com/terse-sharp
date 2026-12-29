using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ValueShapes
{
    public static ExpressionSyntax Bare(ExpressionSyntax expression)
    {
        var inner = expression;

        while (inner is ParenthesizedExpressionSyntax wrapped)
            inner = wrapped.Expression;

        return inner;
    }

    public static ExpressionSyntax Outermost(ExpressionSyntax expression)
    {
        var outer = expression;

        while (outer.Parent is ParenthesizedExpressionSyntax wrapper)
            outer = wrapper;

        return outer;
    }

    public static string CalledName(InvocationExpressionSyntax call) => call.Expression is MemberBindingExpressionSyntax bound
        ? bound.Name.Identifier.ValueText
        : NameOf(call.Expression);

    public static string NameOf(ExpressionSyntax expression) => expression switch
    {
        SimpleNameSyntax name => name.Identifier.ValueText,
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
        _ => "",
    };

    public static bool Same(SyntaxNode left, SyntaxNode right) => SyntaxFactory.AreEquivalent(left, right);

    public static SyntaxNode MemberOf(SyntaxNode node) =>
        node.Ancestors().FirstOrDefault(static ancestor => ancestor is MemberDeclarationSyntax and not GlobalStatementSyntax)
        ?? node.AncestorsAndSelf().Last();

    public static StatementSyntax? Previous(StatementSyntax statement) =>
        statement.Parent is BlockSyntax block && block.Statements.IndexOf(statement) is > 0 and var at ? block.Statements[at - 1] : null;

    public static ExpressionSyntax? NullTested(SyntaxNode node) => node switch
    {
        BinaryExpressionSyntax test when !test.IsKind(SyntaxKind.EqualsExpression) && !test.IsKind(SyntaxKind.NotEqualsExpression) => null,
        BinaryExpressionSyntax test when IsNull(test.Right) => Bare(test.Left),
        BinaryExpressionSyntax test when IsNull(test.Left) => Bare(test.Right),
        IsPatternExpressionSyntax { Pattern: ConstantPatternSyntax { Expression: var value } } test when IsNull(value) => Bare(test.Expression),
        IsPatternExpressionSyntax { Pattern: UnaryPatternSyntax { Pattern: ConstantPatternSyntax { Expression: var value } } } test when IsNull(value) => Bare(test.Expression),
        _ => null,
    };

    public static string Grouped(ExpressionSyntax expression) => expression is BinaryExpressionSyntax or ConditionalExpressionSyntax
        ? "(" + RuleGuards.Shown(expression) + ")"
        : RuleGuards.Shown(expression);

    private static bool IsNull(ExpressionSyntax expression) => expression.IsKind(SyntaxKind.NullLiteralExpression);
}
