using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class BlockingWaitRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.BlockingWait, [SyntaxKind.SimpleMemberAccessExpression, SyntaxKind.MemberBindingExpression], Result),
        new(PolicyRule.BlockingWait, [SyntaxKind.InvocationExpression], Call),
    ];

    private static ImmutableArray<RuleHit> Result(SyntaxNode node, RuleContext context)
    {
        if (node is not ExpressionSyntax access || CallSyntax.NameOf(access) is not "Result" || CallSyntax.ReceiverOf(access) is not { } task)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return IsRead(access, context) && BlockingCalls.Blocks(task, context) ? [BlockingCalls.Hit(access, task, context)] : [];
    }

    private static bool IsRead(ExpressionSyntax access, RuleContext context) =>
        access.Parent is not ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } } }
            && !RuleGuards.IsInQuery(access, context);

    private static ImmutableArray<RuleHit> Call(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || RuleGuards.IsInQuery(call, context))
            return [];

        var hit = CallSyntax.NameOf(call.Expression) switch
        {
            "Wait" => BlockingCalls.Wait(call, context),
            "WaitAll" => BlockingCalls.WaitMany(call, "WhenAll", context),
            "WaitAny" => BlockingCalls.WaitMany(call, "WhenAny", context),
            "GetResult" => BlockingCalls.GetResult(call, context),
            "Sleep" => BlockingCalls.Sleep(call, context),
            _ => AsyncCounterpart.Judge(call, context),
        };

        return hit is null ? [] : [hit];
    }
}
