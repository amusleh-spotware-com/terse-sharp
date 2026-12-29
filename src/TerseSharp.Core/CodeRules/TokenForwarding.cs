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

        return (Misplaced(call, context) ?? Missing(call, context) ?? Unlinked(call, context)) is { } hit ? [hit] : [];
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

    private static RuleHit? Missing(InvocationExpressionSyntax call, RuleContext context) =>
        TokenSlot.Open(call, context) is { } slot && TokenReach.From(call, context) is { } token
            ? new(
                string.Create(CultureInfo.InvariantCulture, $"calls {CallSyntax.TextOf(call.Expression)} without the token {token}"),
                string.Create(CultureInfo.InvariantCulture, $"add the argument {slot.Name}: {token}"))
            : null;

    private static RuleHit? Misplaced(InvocationExpressionSyntax call, RuleContext context)
    {
        if (context.SymbolOf(call) is not IMethodSymbol { Parameters: [.., { IsParams: true } values] } method || !HasTokenOverload(method))
            return null;

        return TokenIn(call, context) is { } token
            ? new(
                string.Create(CultureInfo.InvariantCulture, $"passes {token} as a value of {values.Name}, not as the token"),
                string.Create(CultureInfo.InvariantCulture, $"put the values in one collection and pass {token} after it"))
            : null;
    }

    private static bool HasTokenOverload(IMethodSymbol method) =>
        TaskTypes.IsWork(method.ReturnType)
            && !method.Parameters.Any(TokenSlot.TakesToken)
            && method.ContainingType.GetMembers(method.Name).OfType<IMethodSymbol>().Any(static other => other.Parameters.Any(TokenSlot.TakesToken));

    private static ExpressionSyntax? TokenIn(InvocationExpressionSyntax call, RuleContext context) => call.ArgumentList.Arguments
        .Select(static argument => argument.Expression)
        .FirstOrDefault(expression => TaskTypes.IsToken(context.TypeOf(expression)));

    private static RuleHit? Unlinked(InvocationExpressionSyntax call, RuleContext context) =>
        TaskTypes.IsWork(context.TypeOf(call)) && TokenIn(call, context) is { } passed && TokenReach.LinkedTo(passed, call, context) is { } linked
            ? new(string.Create(CultureInfo.InvariantCulture, $"passes {passed} although {linked} is linked to it"), "pass " + linked) { At = passed, Advisory = true }
            : null;
}
