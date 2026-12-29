using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ValidatorConditions
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.LibraryMisuse, [SyntaxKind.InvocationExpression], Widened)];

    private static ImmutableArray<RuleHit> Widened(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [var condition] } call || !IsCondition(call) || Guarded(call) is not { } guarded)
            return [];

        if (context.Model is not null && !LibraryNames.IsIn(context.SymbolOf(call), ValidatorAsyncRules.Library))
            return [];

        var name = CallSyntax.NameOf(call.Expression);

        return [new("the second " + name + " also decides whether " + guarded + " runs, a condition covers every rule before it", name + "(" + RuleGuards.Shown(condition) + ", ApplyConditionTo.CurrentValidator)") { Advisory = true }];
    }

    private static bool IsCondition(InvocationExpressionSyntax call) =>
        CallSyntax.NameOf(call.Expression) is "When" or "Unless" or "WhenAsync" or "UnlessAsync";

    private static string? Guarded(InvocationExpressionSyntax call)
    {
        InvocationExpressionSyntax[] before = [.. Before(call)];
        var earlier = Array.FindIndex(before, IsCondition);

        return earlier > 0 && before.Take(earlier).Any(IsRule) ? before.Skip(earlier).Where(IsRule).Select(static rule => CallSyntax.NameOf(rule.Expression)).FirstOrDefault() : null;
    }

    private static IEnumerable<InvocationExpressionSyntax> Before(InvocationExpressionSyntax call)
    {
        for (var current = CallSyntax.ReceiverOf(call.Expression) as InvocationExpressionSyntax; current is not null; current = CallSyntax.ReceiverOf(current.Expression) as InvocationExpressionSyntax)
            yield return current;
    }

    private static bool IsRule(InvocationExpressionSyntax call) => !IsCondition(call) && !IsSetting(CallSyntax.NameOf(call.Expression));

    private static bool IsSetting(string name) =>
        name is "RuleFor" or "RuleForEach" or "Cascade" or "Configure" or "OverridePropertyName" || name.StartsWith("With", StringComparison.Ordinal);
}
