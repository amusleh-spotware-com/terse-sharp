using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetChains
{
    public static IEnumerable<InvocationExpressionSyntax> Links(ExpressionSyntax outermost)
    {
        for (ExpressionSyntax? current = outermost; current is InvocationExpressionSyntax call; current = CallSyntax.ReceiverOf(call.Expression))
            yield return call;
    }

    public static bool SharesRoot(ExpressionSyntax left, ExpressionSyntax right) => ValueShapes.Same(RootOf(left), RootOf(right));

    public static SyntaxNode ScopeOf(SyntaxNode node) =>
        AsyncScope.FunctionOf(node) is { } function and not GlobalStatementSyntax ? function : node.SyntaxTree.GetRoot();

    public static IEnumerable<InvocationExpressionSyntax> Calls(SyntaxNode scope, string name) => scope
        .DescendantNodes()
        .OfType<InvocationExpressionSyntax>()
        .Where(call => string.Equals(CallSyntax.NameOf(call.Expression), name, StringComparison.Ordinal));

    public static IEnumerable<StatementSyntax> StatementsBeside(StatementSyntax statement) => statement.Parent switch
    {
        BlockSyntax block => block.Statements,
        GlobalStatementSyntax { Parent: CompilationUnitSyntax unit } => unit.Members.OfType<GlobalStatementSyntax>().Select(static member => member.Statement),
        _ => [],
    };

    public static ImmutableArray<TypeSyntax> TypesOf(InvocationExpressionSyntax call) =>
        call.Expression is MemberAccessExpressionSyntax { Name: GenericNameSyntax generic } ? [.. generic.TypeArgumentList.Arguments] : [];

    public static bool IsBare(InvocationExpressionSyntax call) => call.ArgumentList.Arguments.Count is 0;

    private static ExpressionSyntax RootOf(ExpressionSyntax expression) =>
        expression is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } ? RootOf(access.Expression) : expression;
}
