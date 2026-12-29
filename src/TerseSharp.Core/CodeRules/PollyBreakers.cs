using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class PollyBreakers
{
    private static readonly FrozenSet<string> Breakers = FrozenSet.Create(
        StringComparer.Ordinal,
        "CircuitBreaker",
        "CircuitBreakerAsync",
        "AdvancedCircuitBreaker",
        "AdvancedCircuitBreakerAsync",
        "AddCircuitBreaker");

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.LibraryMisuse, [SyntaxKind.InvocationExpression], Rebuilt)];

    private static ImmutableArray<RuleHit> Rebuilt(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || !IsBreaker(call, context))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return FirstRun(PollyChains.Built(call), context) is { } run
            ? [new("builds a new circuit breaker on every call of " + MethodOf(call) + ", so it never stops a call", "build it once, in a static readonly field or a singleton, and call " + CallSyntax.NameOf(run.Expression) + " on that one")]
            : [];
    }

    private static bool IsBreaker(InvocationExpressionSyntax call, RuleContext context) =>
        Breakers.Contains(CallSyntax.NameOf(call.Expression)) && LibraryNames.RunsOften(call, context) && IsPolly(call, context);

    private static bool IsPolly(InvocationExpressionSyntax call, RuleContext context) =>
        context.Model is null || LibraryNames.IsIn(context.SymbolOf(call), "Polly");

    private static string? MethodOf(SyntaxNode node) => node.FirstAncestorOrSelf<MethodDeclarationSyntax>()?.Identifier.ValueText;

    private static InvocationExpressionSyntax? FirstRun(ExpressionSyntax built, RuleContext context) =>
        PollyChains.CanOpenInOneRun(built) ? null : PollyChains.RunOf(built) ?? OnlyRun(LocalUses.VariableOf(built), context);

    private static InvocationExpressionSyntax? OnlyRun(VariableDeclaratorSyntax? variable, RuleContext context) =>
        variable is not null && LocalUses.UsesOf(variable, context) is [var use] && RunsOnce(use, variable) ? PollyChains.RunOf(use) : null;

    private static bool RunsOnce(IdentifierNameSyntax use, VariableDeclaratorSyntax variable) =>
        AsyncScope.FunctionOf(use) == AsyncScope.FunctionOf(variable)
        && !use.Ancestors().TakeWhile(outer => !outer.Span.Contains(variable.Span)).Any(LibraryNames.IsLoop);
}
