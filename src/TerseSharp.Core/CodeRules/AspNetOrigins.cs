using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetOrigins
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.AspNetCore, [SyntaxKind.InvocationExpression], Opened)];

    private static ImmutableArray<RuleHit> Opened(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: AnonymousFunctionExpressionSyntax test }] } call || CallSyntax.NameOf(call.Expression) is not "SetIsOriginAllowed")
            return [];

        if (!AcceptsAll(test) || !SendsCredentials(call) || IsForDevelopment(call))
            return [];

        return context.Model is null || RuleGuards.IsNamed(context.SymbolOf(call)?.ContainingType, "Microsoft.AspNetCore.Cors.Infrastructure.CorsPolicyBuilder")
            ? [new("every site may send requests with the cookies of the user", "name the origins: WithOrigins(\"https://app.example.com\")")]
            : [];
    }

    private static bool AcceptsAll(AnonymousFunctionExpressionSyntax test) => test switch
    {
        { ExpressionBody: { } body } => body.IsKind(SyntaxKind.TrueLiteralExpression),
        { Block.Statements: [ReturnStatementSyntax { Expression: { } answer }] } => answer.IsKind(SyntaxKind.TrueLiteralExpression),
        _ => false,
    };

    private static bool SendsCredentials(InvocationExpressionSyntax call) =>
        AspNetChains.Calls(AspNetChains.ScopeOf(call), "AllowCredentials").Any(other => AspNetChains.SharesRoot(call, other));

    private static bool IsForDevelopment(InvocationExpressionSyntax call) => call.Ancestors()
        .OfType<IfStatementSyntax>()
        .Any(gate => gate.Condition is InvocationExpressionSyntax && ExceptionSyntax.Mentions(gate.Condition, "IsDevelopment") && gate.Statement.Span.Contains(call.Span));
}
