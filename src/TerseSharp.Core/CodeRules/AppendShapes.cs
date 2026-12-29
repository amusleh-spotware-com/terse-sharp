using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AppendShapes
{
    public static CodeRule Rule { get; } = new(PolicyRule.ExtraCopy, [SyntaxKind.InvocationExpression], Judge);

    public static bool IsAppend(InvocationExpressionSyntax call) =>
        call is { ArgumentList.Arguments: [{ NameColon: null }] } && CallSyntax.NameOf(call.Expression) is "Append";

    public static bool IsBuilder(InvocationExpressionSyntax append, RuleContext context) =>
        context.SymbolOf(append) is IMethodSymbol { ContainingType: var owner } && RuleGuards.IsNamed(owner, "System.Text.StringBuilder");

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax append || !IsAppend(append) || !IsBuiltText(append.ArgumentList.Arguments[0].Expression))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return IsBuilder(append, context) && HitOf(append.ArgumentList.Arguments[0].Expression, context) is { } hit ? [hit] : [];
    }

    private static bool IsBuiltText(ExpressionSyntax text) => text is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression }
        or InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(ToString) }, ArgumentList.Arguments: [] };

    private static RuleHit? HitOf(ExpressionSyntax text, RuleContext context) => text switch
    {
        BinaryExpressionSyntax when TextParts.PartsOf(text, context) is { Length: > 1 } parts => new("joins " + RuleGuards.Shown(text) + " into a string before appending it", TextParts.Appended(parts)),
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: var value } } when TextParts.IsAppendable(context.TypeOf(value)) => new("builds the string " + RuleGuards.Shown(text) + " only to append it", TextParts.Appended([value])),
        _ => null,
    };
}
