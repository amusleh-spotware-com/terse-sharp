using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class RenderRequest
{
    public static ExpressionSyntax? Named(SyntaxNode node) =>
        node is IdentifierNameSyntax { Identifier.ValueText: "StateHasChanged" } name ? Whole(name) : null;

    public static ExpressionSyntax Whole(SimpleNameSyntax name) =>
        name.Parent is MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } access ? access : name;

    public static SyntaxNode? WorkOf(ExpressionSyntax named) =>
        named.Parent is InvocationExpressionSyntax call ? StraightPath.FunctionOf(call) : named;

    public static bool IsRenderer(ExpressionSyntax request, RuleContext context) =>
        context.Model is null || BlazorTypes.IsComponent(context.SymbolOf(request)?.ContainingType);
}
