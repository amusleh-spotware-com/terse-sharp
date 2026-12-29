using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CapturingFactoryShape
{
    private const string Cache = "System.Collections.Concurrent.ConcurrentDictionary`2";

    public static CodeRule Rule { get; } = new(PolicyRule.PerCallFactory, [SyntaxKind.InvocationExpression], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: var key }, { Expression: AnonymousFunctionExpressionSyntax factory }] } call || CallSyntax.NameOf(call.Expression) is not "GetOrAdd")
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        if (!IsCache(call, context) || Captures.UsesInstance(factory, context))
            return [];

        return Captures.CapturedBy(factory, context) is { Length: > 0 } captured
            ? [new("allocates a closure over " + string.Join(", ", captured.Select(static symbol => symbol.Name)) + " on every call, also when the key is there", FixOf(call, key, captured, context))]
            : [];
    }

    private static bool IsCache(InvocationExpressionSyntax call, RuleContext context) =>
        context.SymbolOf(call) is IMethodSymbol { ContainingType: var owner }
        && RuleGuards.IsNamed(owner, Cache)
        && context.Compilations.All(static compilation => compilation.GetTypesByMetadataName(Cache).Any(static type => type.GetMembers("GetOrAdd").Any(static member => member is IMethodSymbol { Parameters.Length: 3 })));

    private static string FixOf(InvocationExpressionSyntax call, ExpressionSyntax key, ImmutableArray<ISymbol> captured, RuleContext context)
    {
        var modifier = context.Compiles(LanguageFeature.StaticLambda) ? "static " : "";
        var start = RuleGuards.Shown(call.Expression) + "(" + RuleGuards.Shown(key) + ", " + modifier;
        var keySymbol = context.SymbolOf(key);
        string[] state = [.. captured.Where(symbol => !SymbolEqualityComparer.Default.Equals(symbol, keySymbol)).Select(static symbol => symbol.Name)];

        return state switch
        {
            [] => start + "key => ...), which reads key instead of " + RuleGuards.Shown(key),
            [var only] => start + "(key, " + only + ") => ..., " + only + ")",
            _ => start + "(key, state) => ..., (" + string.Join(", ", state) + "))",
        };
    }
}
