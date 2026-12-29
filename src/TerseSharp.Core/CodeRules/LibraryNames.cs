using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LibraryNames
{
    public static bool IsIn(ISymbol? symbol, string root) =>
        symbol?.ContainingNamespace?.ToDisplayString() is { } space && IsUnder(space, root);

    public static InvocationExpressionSyntax? Dropped(SyntaxNode node) =>
        node is ExpressionStatementSyntax statement ? CallOf(statement.Expression) : null;

    public static InvocationExpressionSyntax? DroppedOrDiscarded(SyntaxNode node) => node switch
    {
        ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.ValueText: "_" }, Right: var value } } => CallOf(value),
        _ => Dropped(node),
    };

    public static bool IsReceiver(ExpressionSyntax expression) =>
        expression.Parent is MemberAccessExpressionSyntax access && access.Expression == expression;

    public static bool IsLoop(SyntaxNode node) =>
        node is ForStatementSyntax or CommonForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax;

    public static bool RunsOften(SyntaxNode node, RuleContext context) =>
        !context.IsTest
        && node.FirstAncestorOrSelf<MemberDeclarationSyntax>() is MethodDeclarationSyntax { Identifier.ValueText: not ("Main" or "ExecuteAsync" or "StartAsync") } method
        && !TestLibraries.LooksLikeTest(method);

    private static bool IsUnder(string space, string root) =>
        space.StartsWith(root, StringComparison.Ordinal) && (space.Length == root.Length || space[root.Length] is '.');

    private static InvocationExpressionSyntax? CallOf(ExpressionSyntax expression) => expression switch
    {
        InvocationExpressionSyntax call => call,
        ConditionalAccessExpressionSyntax access => CallOf(access.WhenNotNull),
        _ => null,
    };
}
