using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnityFrameQueries
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.Unity, [SyntaxKind.InvocationExpression], Called),
        new(PolicyRule.Unity, [SyntaxKind.QueryExpression], Written),
    ];

    private static ImmutableArray<RuleHit> Called(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || !Allocates(call, context) || Continues(call, context))
            return [];

        return Found(CallSyntax.NameOf(call.Expression), call, context);
    }

    private static ImmutableArray<RuleHit> Written(SyntaxNode node, RuleContext context) => Found("the LINQ query", node, context);

    private static ImmutableArray<RuleHit> Found(string query, SyntaxNode node, RuleContext context) => UnityFrames.NameAround(node, context) is { } frame
        ? [new(query + " allocates on every " + frame, "loop over the source and fill a list kept in a field") { Advisory = true }]
        : [];

    private static bool Allocates(InvocationExpressionSyntax call, RuleContext context) =>
        !IsFree(call) && (context.Model is null || UnityTypes.IsMemberOf(context.SymbolOf(call), "System.Linq.Enumerable"));

    private static bool Continues(InvocationExpressionSyntax call, RuleContext context) =>
        CallSyntax.ReceiverOf(call.Expression) is { } source && ValueShapes.Bare(source) switch
        {
            InvocationExpressionSyntax earlier => Allocates(earlier, context),
            QueryExpressionSyntax => true,
            _ => false,
        };

    private static bool IsFree(InvocationExpressionSyntax call) => (CallSyntax.NameOf(call.Expression), call.ArgumentList.Arguments.Count) is
        ("Count" or "Any" or "First" or "Last" or "FirstOrDefault" or "LastOrDefault" or "Empty" or "AsEnumerable", 0)
        or ("Contains" or "ElementAt" or "ElementAtOrDefault", 1);
}
