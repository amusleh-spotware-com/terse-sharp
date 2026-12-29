using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ResultUseShape
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ErrorsAsResults, [SyntaxKind.ExpressionStatement, SyntaxKind.ArrowExpressionClause], Dropped),
        new(PolicyRule.ErrorsAsResults, [SyntaxKind.SimpleMemberAccessExpression], Untested),
    ];

    private static ImmutableArray<RuleHit> Dropped(SyntaxNode node, RuleContext context)
    {
        if (DroppedCall.ValueOf(node) is not { } expression || Call(expression) is not { } call)
            return [];

        if (context.Model is null)
            return ErrorsAsResultsRule.Candidates(context);

        return IsFresh(expression, context)
            ? [new("drops the " + context.TypeOf(expression)?.Name + " that " + RuleGuards.Shown(call.Expression) + " returns", "keep it and handle the failure: var result = " + RuleGuards.Shown(expression))]
            : [];
    }

    private static ImmutableArray<RuleHit> Untested(SyntaxNode node, RuleContext context)
    {
        if (node is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Value" } access)
            return [];

        if (context.Model is null)
            return ErrorsAsResultsRule.Candidates(context);

        var receiver = access.Expression is ParenthesizedExpressionSyntax wrapped ? wrapped.Expression : access.Expression;

        return IsFresh(receiver, context) || IsOnlyRead(receiver, context)
            ? [new("reads Value of " + RuleGuards.Shown(receiver) + " without testing for success", "test it first, or match on it with a switch")]
            : [];
    }

    private static InvocationExpressionSyntax? Call(ExpressionSyntax expression) => expression switch
    {
        InvocationExpressionSyntax call => call,
        AwaitExpressionSyntax { Expression: InvocationExpressionSyntax call } => call,
        _ => null,
    };

    private static bool IsFresh(ExpressionSyntax expression, RuleContext context) =>
        Call(expression) is { } call
        && ErrorsAsResultsRule.IsResult(context.TypeOf(expression), context)
        && !IsChained(call, context);

    private static bool IsChained(InvocationExpressionSyntax call, RuleContext context) =>
        call.Expression is MemberAccessExpressionSyntax access && ErrorsAsResultsRule.IsResult(context.TypeOf(access.Expression), context);

    private static bool IsOnlyRead(ExpressionSyntax receiver, RuleContext context)
    {
        if (receiver is not IdentifierNameSyntax name || !IsSetByCall(context.SymbolOf(name), context))
            return false;

        return name.FirstAncestorOrSelf<MemberDeclarationSyntax>() is { } member and not GlobalStatementSyntax
            && member.DescendantNodes()
                .OfType<IdentifierNameSyntax>()
                .Where(found => string.Equals(found.Identifier.ValueText, name.Identifier.ValueText, StringComparison.Ordinal))
                .All(IsValueRead);
    }

    private static bool IsSetByCall(ISymbol? symbol, RuleContext context) =>
        symbol is ILocalSymbol { DeclaringSyntaxReferences: [var reference] }
        && reference.GetSyntax(context.Token) is VariableDeclaratorSyntax { Initializer.Value: { } value }
        && IsFresh(value, context);

    private static bool IsValueRead(IdentifierNameSyntax name) =>
        name.Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Value" } access && access.Expression == name;
}
