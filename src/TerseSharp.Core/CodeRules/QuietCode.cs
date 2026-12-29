using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class QuietCode
{
    public static bool IsQuiet(SyntaxNode code, RuleContext context) => code.DescendantNodesAndSelf().All(node => IsQuietNode(node, context));

    public static bool IsPure(SyntaxNode code, RuleContext context) => IsQuiet(code, context) && code.DescendantNodesAndSelf().All(node => IsPureNode(node, context));

    private static bool IsQuietNode(SyntaxNode node, RuleContext context) => node switch
    {
        SimpleNameSyntax name => context.SymbolOf(name) is not IMethodSymbol method || IsHarmless(name, method, context),
        AssignmentExpressionSyntax assignment => assignment.Parent is InitializerExpressionSyntax || context.SymbolOf(assignment.Left) is ILocalSymbol,
        InvocationExpressionSyntax call => context.SymbolOf(call) is IMethodSymbol { MethodKind: not MethodKind.DelegateInvoke },
        AwaitExpressionSyntax or YieldStatementSyntax => false,
        _ => true,
    };

    private static bool IsPureNode(SyntaxNode node, RuleContext context) => node switch
    {
        SimpleNameSyntax name => !CollectionCalls.MayChange(name, context),
        AssignmentExpressionSyntax => false,
        _ => node.Kind() is not (SyntaxKind.PostIncrementExpression or SyntaxKind.PostDecrementExpression or SyntaxKind.PreIncrementExpression or SyntaxKind.PreDecrementExpression),
    };

    private static bool IsHarmless(SimpleNameSyntax name, IMethodSymbol method, RuleContext context) =>
        IsFramework(method) && (!CollectionCalls.MayChange(name, context) || CollectionCalls.IsOnNewLocal(name, context));

    private static bool IsFramework(IMethodSymbol method) =>
        method.DeclaringSyntaxReferences.IsEmpty && method.ContainingNamespace?.ToDisplayString().StartsWith(nameof(System), StringComparison.Ordinal) is true;
}
