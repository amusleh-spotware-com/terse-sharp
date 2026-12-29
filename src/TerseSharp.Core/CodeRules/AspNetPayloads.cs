using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetPayloads
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.AspNetCore, [SyntaxKind.InvocationExpression], Sent)];

    private static ImmutableArray<RuleHit> Sent(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [{ NameColon: null, Expression: var value }, ..] } call || !MayMislead(call, value))
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return IsFactory(context.SymbolOf(call)?.ContainingType) ? Judged(call, value, context) : [];
    }

    private static bool MayMislead(InvocationExpressionSyntax call, ExpressionSyntax value) =>
        CallSyntax.NameOf(call.Expression) is "Ok" or "Json"
        && value is not (LiteralExpressionSyntax or BaseObjectCreationExpressionSyntax or AnonymousObjectCreationExpressionSyntax or AwaitExpressionSyntax);

    private static bool IsFactory(INamedTypeSymbol? type) =>
        AspNetTypes.IsAny(type, "Microsoft.AspNetCore.Http.Results", "Microsoft.AspNetCore.Http.TypedResults", AspNetTypes.ControllerBase);

    private static ImmutableArray<RuleHit> Judged(InvocationExpressionSyntax call, ExpressionSyntax value, RuleContext context)
    {
        var type = context.TypeOf(value);
        var callee = CallSyntax.TextOf(call.Expression);

        if (TaskTypes.IsWork(type))
            return [new(callee + " gets the task " + RuleGuards.Shown(value) + ", not its result", "pass its result: " + AsyncScope.AwaitFix(call, OperandSyntax.Primary(value), context))];

        return type is { IsTupleType: true } && !WritesFields(call, context)
            ? [new(callee + " gets a tuple, whose fields JSON leaves out, so the client reads {}", "pass a record or an anonymous type with one property per value")]
            : [];
    }

    private static bool WritesFields(InvocationExpressionSyntax call, RuleContext context) =>
        call.ArgumentList.Arguments.Count > 1 || context.References("Microsoft.Extensions.DependencyInjection.NewtonsoftJsonMvcBuilderExtensions");
}
