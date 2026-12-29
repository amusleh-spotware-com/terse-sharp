using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class GroupShape
{
    public static CodeRule Rule { get; } = new(PolicyRule.LinqWaste, [SyntaxKind.InvocationExpression], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: InvocationExpressionSyntax { ArgumentList.Arguments.Count: 1 } groups } } call || CallSyntax.NameOf(groups.Expression) is not nameof(Enumerable.GroupBy) || ReplacementOf(call) is not { } member)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        if (!LinqCalls.IsLinq(call, context) || !CanReplace(groups, member, context))
            return [];

        return [new("builds every group only to take its " + (member is nameof(Enumerable.CountBy) ? "count" : "first item"), FixOf(call, groups, member))];
    }

    private static string? ReplacementOf(InvocationExpressionSyntax call) => (CallSyntax.NameOf(call.Expression), call.ArgumentList.Arguments) switch
    {
        (nameof(Enumerable.Select), [var result]) when LambdaParts.From(result.Expression) is { } group => IsFirst(group) ? nameof(Enumerable.DistinctBy) : CountedBy(group),
        (nameof(Enumerable.ToDictionary), [var key, var value]) when LambdaParts.From(key.Expression)?.Reads("Key") is true && LambdaParts.From(value.Expression) is { } group && IsCall(group.Body, group, nameof(Enumerable.Count)) => nameof(Enumerable.CountBy),
        _ => null,
    };

    private static bool IsFirst(LambdaParts group) =>
        IsCall(group.Body, group, nameof(Enumerable.First)) || IsCall(group.Body, group, nameof(Enumerable.FirstOrDefault));

    private static string? CountedBy(LambdaParts group)
    {
        ExpressionSyntax[] uses = [.. group.Body.DescendantNodesAndSelf().OfType<ExpressionSyntax>().Where(group.IsItem)];
        var counts = uses.Count(use => use.Parent?.Parent is InvocationExpressionSyntax call && IsCall(call, group, nameof(Enumerable.Count)));
        var keys = uses.Count(static use => use.Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Key" });

        return counts > 0 && counts + keys == uses.Length ? nameof(Enumerable.CountBy) : null;
    }

    private static bool IsCall(ExpressionSyntax body, LambdaParts group, string member) =>
        body is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access, ArgumentList.Arguments: [] }
        && group.IsItem(access.Expression)
        && string.Equals(access.Name.Identifier.ValueText, member, StringComparison.Ordinal);

    private static bool CanReplace(InvocationExpressionSyntax groups, string member, RuleContext context) =>
        context.SymbolOf(groups) is IMethodSymbol { TypeArguments: [_, var key] } method && LinqCalls.IsLinq(method) && IsOffered(member, key, context);

    private static bool IsOffered(string member, ITypeSymbol key, RuleContext context) =>
        member is nameof(Enumerable.CountBy) ? IsNeverNull(key) && LinqCalls.Offers(context, member, 3) : LinqCalls.Offers(context, member, 2);

    private static bool IsNeverNull(ITypeSymbol key) => key switch
    {
        { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } => false,
        { IsValueType: true } or { NullableAnnotation: NullableAnnotation.NotAnnotated } => true,
        _ => false,
    };

    private static string FixOf(InvocationExpressionSyntax call, InvocationExpressionSyntax groups, string member)
    {
        var fix = RuleGuards.Shown(CallSyntax.ReceiverOf(groups.Expression) ?? groups) + "." + member + RuleGuards.Shown(groups.ArgumentList);

        return (member, CallSyntax.NameOf(call.Expression)) switch
        {
            (nameof(Enumerable.CountBy), nameof(Enumerable.Select)) => fix + ", whose pairs hold the key and the count as Key and Value",
            (nameof(Enumerable.CountBy), _) => fix + ".ToDictionary()",
            _ => fix,
        };
    }
}
