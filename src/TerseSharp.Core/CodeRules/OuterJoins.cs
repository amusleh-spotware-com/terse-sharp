using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class OuterJoins
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ModernApi, [SyntaxKind.InvocationExpression], Flattened),
    ];

    private static ImmutableArray<RuleHit> Flattened(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [var rows, var result] } call || Joined(call) is not { } joined)
            return [];

        if (GroupName(rows.Expression) is not { } group || ExceptionSyntax.Mentions(result, group))
            return [];

        if (!ModernSequences.IsInMemory(call, "LeftJoin", context) || !ModernSequences.IsInMemory(joined, "LeftJoin", context))
            return [];

        return [new("GroupJoin, SelectMany and DefaultIfEmpty write a left join by hand", Rewritten(joined) + Unmatched(call, joined, context))];
    }

    private static InvocationExpressionSyntax? Joined(InvocationExpressionSyntax call) =>
        call.Expression is MemberAccessExpressionSyntax
        {
            Name.Identifier.ValueText: "SelectMany",
            Expression: InvocationExpressionSyntax
            {
                Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "GroupJoin" },
                ArgumentList.Arguments.Count: 4 or 5,
            } joined,
        }
            ? joined
            : null;

    private static string? GroupName(ExpressionSyntax rows) =>
        rows is LambdaExpressionSyntax
        {
            Body: InvocationExpressionSyntax
            {
                Expression: MemberAccessExpressionSyntax
                {
                    Name.Identifier.ValueText: "DefaultIfEmpty",
                    Expression: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax } group,
                },
                ArgumentList.Arguments.Count: 0,
            },
        }
            ? group.Name.Identifier.ValueText
            : null;

    private static string Rewritten(InvocationExpressionSyntax joined)
    {
        var given = joined.ArgumentList.Arguments.Select(static argument => RuleGuards.Shown(argument)).ToArray();
        string[] arguments = [.. given[..3], "(left, right) => ...", .. given[4..]];

        return SourceOf(joined) + ".LeftJoin(" + string.Join(", ", arguments) + ")";
    }

    private static string SourceOf(InvocationExpressionSyntax joined) =>
        CallSyntax.ReceiverOf(joined.Expression) is { } source ? RuleGuards.Shown(source) : "";

    private static string Unmatched(InvocationExpressionSyntax call, InvocationExpressionSyntax joined, RuleContext context) =>
        call.Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Concat" or "Union" } added && context.Resolves("System.Linq.Enumerable", "FullJoin")
            ? "; use FullJoin if the " + added.Name + " adds the rows only " + RuleGuards.Shown(joined.ArgumentList.Arguments[0]) + " has"
            : "";
}
