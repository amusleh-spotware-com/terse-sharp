using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ModernSequences
{
    private const string Sequences = "System.Linq.Enumerable";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ModernApi, [SyntaxKind.InvocationExpression], Shuffled),
        new(PolicyRule.ModernApi, [SyntaxKind.InvocationExpression], Numbered),
    ];

    public static bool IsInMemory(InvocationExpressionSyntax call, string replacement, RuleContext context)
    {
        if (context.Model is null)
            return true;

        return IsSequenceCall(context.SymbolOf(call))
            && context.Resolves(Sequences, replacement)
            && !RuleGuards.IsInQuery(call, context);
    }

    private static ImmutableArray<RuleHit> Shuffled(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "OrderBy" or "OrderByDescending" } access } call)
            return [];

        if (!IsRandomKey(call, context) || !IsInMemory(call, "Shuffle", context))
            return [];

        return [new("sorts by Guid.NewGuid() to shuffle", RuleGuards.Shown(access.Expression) + ".Shuffle()")];
    }

    private static ImmutableArray<RuleHit> Numbered(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Select" } access, ArgumentList.Arguments: [{ Expression: ParenthesizedLambdaExpressionSyntax pairing }] } call)
            return [];

        if (!IsPair(pairing) || !IsInMemory(call, "Index", context))
            return [];

        return [new("numbers the items by hand", RuleGuards.Shown(access.Expression) + ".Index(), which yields (Index, Item)")];
    }

    private static bool IsSequenceCall(ISymbol? called) =>
        called is IMethodSymbol { ReducedFrom.ContainingType: var owner } && RuleGuards.IsNamed(owner, Sequences);

    private static bool IsRandomKey(InvocationExpressionSyntax call, RuleContext context) =>
        call.ArgumentList.Arguments is [{ Expression: LambdaExpressionSyntax { Body: InvocationExpressionSyntax key } }]
        && CallSyntax.NameOf(key.Expression) is "NewGuid"
        && IsGuidMember(key, context);

    private static bool IsGuidMember(InvocationExpressionSyntax key, RuleContext context) =>
        context.Model is null || RuleGuards.IsNamed(context.SymbolOf(key)?.ContainingType, "System.Guid");

    private static bool IsPair(ParenthesizedLambdaExpressionSyntax pairing) =>
        pairing is { ParameterList.Parameters: { Count: 2 } parameters, Body: TupleExpressionSyntax { Arguments: { Count: 2 } parts } }
        && parameters.Select(static parameter => parameter.Identifier.ValueText).Order(StringComparer.Ordinal)
            .SequenceEqual(parts.Select(static part => part.Expression.ToString()).Order(StringComparer.Ordinal), StringComparer.Ordinal);
}
