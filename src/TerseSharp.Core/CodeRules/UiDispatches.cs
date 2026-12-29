using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiDispatches
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.UiCode, [SyntaxKind.AwaitExpression], HalfAwaited)];

    private static ImmutableArray<RuleHit> HalfAwaited(SyntaxNode node, RuleContext context)
    {
        if (node is not AwaitExpressionSyntax { Parent: ExpressionStatementSyntax or ArrowExpressionClauseSyntax } awaited || DispatchOf(awaited.Expression) is not { } call)
            return [];

        if (context.Model is not null && !ReturnsInnerTask(context.SymbolOf(call)))
            return [];

        var callee = RuleGuards.Shown(call.Expression);

        return [new("await " + callee + " returns at the first await of its async lambda, the rest and its exceptions are lost", "await await " + callee + "(...)")];
    }

    private static InvocationExpressionSyntax? DispatchOf(ExpressionSyntax awaited) =>
        WithoutTask(CallSyntax.Unwrapped(awaited)) is InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: AnonymousFunctionExpressionSyntax { AsyncKeyword.RawKind: (int)SyntaxKind.AsyncKeyword } }, ..] } call
        && CallSyntax.NameOf(call.Expression) is "InvokeAsync"
            ? call
            : null;

    private static ExpressionSyntax WithoutTask(ExpressionSyntax awaited) =>
        awaited is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Task" } access ? access.Expression : awaited;

    private static bool ReturnsInnerTask(ISymbol? called) =>
        called is IMethodSymbol { ReturnType: INamedTypeSymbol { TypeArguments: [var inner] } } method
        && TaskTypes.IsTask(inner)
        && RuleGuards.IsNamed(method.ContainingType, "System.Windows.Threading.Dispatcher");
}
