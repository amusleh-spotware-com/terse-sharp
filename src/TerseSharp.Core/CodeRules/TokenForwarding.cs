using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TokenForwarding
{
    public static ImmutableArray<RuleHit> Calls(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || IsMeantToFinish(call))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        if (RuleGuards.IsInQuery(call, context))
            return [];

        return (Misplaced(call, context) ?? Missing(call, context)) is { } hit ? [hit] : [];
    }

    public static ImmutableArray<RuleHit> Streams(SyntaxNode node, RuleContext context)
    {
        if (node is not CommonForEachStatementSyntax { AwaitKeyword.RawKind: not 0, Expression: IdentifierNameSyntax or MemberAccessExpressionSyntax } loop || TokenScope.IsCleanup(loop))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        if (!IsGiven(loop.Expression, context) || TokenReach.From(loop, context) is not { } token)
            return [];

        var shown = RuleGuards.Shown(loop.Expression);

        return
        [
            new(
                string.Create(CultureInfo.InvariantCulture, $"reads {shown} without the token {token}"),
                string.Create(CultureInfo.InvariantCulture, $"await foreach over {shown}.WithCancellation({token})")) { At = loop.Expression },
        ];
    }

    private static bool IsMeantToFinish(InvocationExpressionSyntax call) =>
        call.Parent is AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.ValueText: "_" } } || TokenScope.IsCleanup(call);

    private static bool IsGiven(ExpressionSyntax sequence, RuleContext context) =>
        TaskTypes.IsStream(context.TypeOf(sequence)) && context.SymbolOf(sequence) is IParameterSymbol or IFieldSymbol or IPropertySymbol;

    private static RuleHit? Missing(InvocationExpressionSyntax call, RuleContext context)
    {
        if (TokenSlot.Open(call, context) is not { } slot || TokenReach.Nearest(call, context) is not { } token || IsPause(call, token))
            return null;

        return new(
            string.Create(CultureInfo.InvariantCulture, $"calls {CallSyntax.TextOf(call.Expression)} without the token {token.Expression}"),
            TokenSlot.GathersValues(call, context) ? Gathered(slot, token.Expression) : string.Create(CultureInfo.InvariantCulture, $"add the argument {slot.Name}: {token.Expression}"));
    }

    private static RuleHit? Misplaced(InvocationExpressionSyntax call, RuleContext context)
    {
        if (context.SymbolOf(call) is not IMethodSymbol { Parameters: [.., { IsParams: true } values] } method || TokenOverload(method) is not { } slot)
            return null;

        return TokenIn(call, context) is { } token
            ? new(
                string.Create(CultureInfo.InvariantCulture, $"passes {token} as a value of {values.Name}, not as the token"),
                Gathered(slot, token.ToString()))
            : null;
    }

    private static string Gathered(IParameterSymbol slot, string token) => slot.ContainingSymbol is IMethodSymbol { Parameters: [.., { IsParams: true }] }
        ? "pass " + token + " before the values"
        : "put the values in one collection and pass " + token + " after it";

    private static IParameterSymbol? TokenOverload(IMethodSymbol method) =>
        TaskTypes.IsWork(method.ReturnType) && !method.Parameters.Any(TokenSlot.TakesToken)
            ? method.ContainingType.GetMembers(method.Name).OfType<IMethodSymbol>().SelectMany(static other => other.Parameters).FirstOrDefault(TokenSlot.TakesToken)
            : null;

    private static ExpressionSyntax? TokenIn(InvocationExpressionSyntax call, RuleContext context) => call.ArgumentList.Arguments
        .Select(static argument => argument.Expression)
        .FirstOrDefault(expression => TaskTypes.IsToken(context.TypeOf(expression)));

    private static bool IsPause(InvocationExpressionSyntax call, ReachableToken token) =>
        token.Nearness >= TokenNearness.Member && CallSyntax.NameOf(call.Expression) is "Delay";
}
