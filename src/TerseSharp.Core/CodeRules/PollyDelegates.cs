using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class PollyDelegates
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.LibraryMisuse, [SyntaxKind.InvocationExpression], Unwatched)];

    private static ImmutableArray<RuleHit> Unwatched(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments.Count: > 0, Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Execute" or "ExecuteAndCapture" } access } call)
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return context.SymbolOf(call) is IMethodSymbol method && IsPolicy(method.ContainingType) && ReturnsWork(method.ReturnType)
            ? [new(OperandSyntax.OneLine(access) + " is over when the task is created, so a failure inside the task is neither handled nor retried", Repair(access, method))]
            : [];
    }

    private static bool IsPolicy(INamedTypeSymbol type) =>
        type.Name is "Policy" or "ISyncPolicy" or "ResiliencePipeline" && AspNetTypes.IsDeclaredIn(type, "Polly");

    private static bool ReturnsWork(ITypeSymbol type) =>
        TaskTypes.IsWork(type) || (type is INamedTypeSymbol { Name: "PolicyResult", TypeArguments: [var result] } && TaskTypes.IsWork(result));

    private static string Repair(MemberAccessExpressionSyntax access, IMethodSymbol method)
    {
        var awaited = "await " + OperandSyntax.OneLine(access) + "Async(...)";

        return method.ContainingType.Name.StartsWith("ResiliencePipeline", StringComparison.Ordinal)
            ? awaited
            : "build the policy with an Async method such as WaitAndRetryAsync, then " + awaited;
    }
}
