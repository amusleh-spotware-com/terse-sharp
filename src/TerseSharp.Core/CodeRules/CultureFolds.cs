using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CultureFolds
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.CultureDefault, [SyntaxKind.EqualsExpression, SyntaxKind.NotEqualsExpression], Operator),
        new(PolicyRule.CultureDefault, [SyntaxKind.InvocationExpression], Call),
    ];

    private static ImmutableArray<RuleHit> Operator(SyntaxNode node, RuleContext context)
    {
        if (node is not BinaryExpressionSyntax comparison || CaseFolds.Pair(comparison.Left, comparison.Right, context) is not { } pair)
            return [];

        return RuleGuards.IsInQuery(node, context) ? [] : [new(pair.Measured, FoldFixes.Operator(comparison, pair, context))];
    }

    private static ImmutableArray<RuleHit> Call(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || CaseFolds.InCall(call, context) is not { } pair)
            return [];

        return RuleGuards.IsInQuery(node, context) ? [] : [new(pair.Measured, FoldFixes.Call(call, pair, context))];
    }
}
