using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class PairShape
{
    public static CodeRule Rule { get; } = new(PolicyRule.LinqWaste, [SyntaxKind.InvocationExpression], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(Enumerable.ToDictionary) } access, ArgumentList.Arguments: [var key, var value] } call || !Takes(key, "Key") || !Takes(value, "Value"))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return HoldsPairs(call, context) && LinqCalls.Offers(context, nameof(Enumerable.ToDictionary), 1)
            ? [new("takes apart pairs that ToDictionary() copies whole", RuleGuards.Shown(access) + "()")]
            : [];
    }

    private static bool Takes(ArgumentSyntax selector, string member) => LambdaParts.From(selector.Expression)?.Reads(member) is true;

    private static bool HoldsPairs(InvocationExpressionSyntax call, RuleContext context) =>
        context.SymbolOf(call) is IMethodSymbol { TypeArguments: [var item, ..] } method
        && LinqCalls.IsLinq(method)
        && RuleGuards.IsNamed(item, "System.Collections.Generic.KeyValuePair`2");
}
