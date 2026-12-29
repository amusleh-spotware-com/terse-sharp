using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CancellationTokenRules
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.CancellationToken, [SyntaxKind.InvocationExpression], TokenForwarding.Calls),
        new(PolicyRule.CancellationToken, [SyntaxKind.ForEachStatement, SyntaxKind.ForEachVariableStatement], TokenForwarding.Streams),
        new(PolicyRule.AcceptToken, [SyntaxKind.MethodDeclaration], TokenAcceptance.Methods),
        new(PolicyRule.ExplicitNoToken, [SyntaxKind.InvocationExpression], Refusals),
    ];

    private static ImmutableArray<RuleHit> Refusals(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || TokenScope.IsCleanup(call))
            return [];

        if (call.ArgumentList.Arguments.Select(static argument => argument.Expression).FirstOrDefault(argument => IsNone(argument, context)) is not { } none)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(call) is IMethodSymbol method && !TokenSlot.StartsWork(method) && TokenReach.From(call, context) is { } token
            ? [new(string.Create(CultureInfo.InvariantCulture, $"passes {RuleGuards.Shown(none)} while the token {token} is in reach"), "pass " + token) { At = none }]
            : [];
    }

    private static bool IsNone(ExpressionSyntax argument, RuleContext context) =>
        MayBeNone(argument) && (context.Model is null || TaskTypes.IsToken(context.ConvertedTypeOf(argument)));

    private static bool MayBeNone(ExpressionSyntax argument) =>
        argument is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "None" } or DefaultExpressionSyntax || argument.IsKind(SyntaxKind.DefaultLiteralExpression);
}
