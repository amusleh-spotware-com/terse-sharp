using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class StraightPath
{
    public static SyntaxNode? FunctionOf(SyntaxNode node) => node.Ancestors().FirstOrDefault(static ancestor =>
        ancestor is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or BaseMethodDeclarationSyntax or AccessorDeclarationSyntax);

    public static bool Reaches(SyntaxNode step, MethodDeclarationSyntax method) =>
        !Between(step, method).Any(IsConditional) && !method.DescendantNodes().TakeWhile(node => node.SpanStart < step.SpanStart).Any(IsExit);

    public static bool IsTried(SyntaxNode step, MethodDeclarationSyntax method) =>
        Between(step, method).Any(static ancestor => ancestor is TryStatementSyntax);

    private static IEnumerable<SyntaxNode> Between(SyntaxNode step, MethodDeclarationSyntax method) =>
        step.Ancestors().TakeWhile(ancestor => ancestor != method);

    private static bool IsConditional(SyntaxNode node) => IsBranch(node) || IsShortCircuit(node);

    private static bool IsBranch(SyntaxNode node) => node is IfStatementSyntax or SwitchStatementSyntax or SwitchExpressionSyntax
        or ForStatementSyntax or CommonForEachStatementSyntax or WhileStatementSyntax or CatchClauseSyntax;

    private static bool IsShortCircuit(SyntaxNode node) => node.Kind() is SyntaxKind.ConditionalExpression or SyntaxKind.ConditionalAccessExpression
        or SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression or SyntaxKind.CoalesceExpression;

    private static bool IsExit(SyntaxNode node) => node is ReturnStatementSyntax or ThrowStatementSyntax;
}
