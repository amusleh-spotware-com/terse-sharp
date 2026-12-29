using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetMiddleware
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.AspNetCore, [SyntaxKind.InvocationExpression], Written),
        new(PolicyRule.AspNetCore, [SyntaxKind.ExpressionStatement], Continued),
    ];

    private static ImmutableArray<RuleHit> Written(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "WriteAsync" or "WriteAsJsonAsync" } access } call)
            return [];

        if (call.FirstAncestorOrSelf<StatementSyntax>() is not ExpressionStatementSyntax statement || !ReachesNext(statement, context) || AspNetNext.SwapsBody(call))
            return [];

        return context.Model is null || IsResponse(access.Expression, context)
            ? [new("the response is written before next runs, so what follows cannot set a status or a header", "end the middleware with return after the write, or leave the writing to what follows")]
            : [];
    }

    private static ImmutableArray<RuleHit> Continued(SyntaxNode node, RuleContext context)
    {
        if (node is not ExpressionStatementSyntax statement || !AspNetNext.IsNext(statement, context) || LateHeader(statement, context) is not { } header)
            return [];

        return ExceptionSyntax.Mentions(AspNetChains.ScopeOf(statement), "HasStarted") || AspNetNext.SwapsBody(statement)
            ? []
            : [new("sets a response header after next, when the response has usually started", "set it before next, or inside " + RuleGuards.Shown(header.Expression) + ".OnStarting(...)") { At = header, Advisory = true }];
    }

    private static MemberAccessExpressionSyntax? LateHeader(StatementSyntax next, RuleContext context) => StatementOrder.From(next)
        .Skip(1)
        .SelectMany(ExceptionSyntax.Within)
        .Select(Headers)
        .OfType<MemberAccessExpressionSyntax>()
        .FirstOrDefault(access => access.Name.Identifier.ValueText is "Headers" && (context.Model is null || IsResponse(access.Expression, context)));

    private static ExpressionSyntax? Headers(SyntaxNode node) => node switch
    {
        AssignmentExpressionSyntax { Left: ElementAccessExpressionSyntax entry } => entry.Expression,
        AssignmentExpressionSyntax { Left: MemberAccessExpressionSyntax entry } => entry.Expression,
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Append" or "Add" or "TryAdd" } access } => access.Expression,
        _ => null,
    };

    private static bool ReachesNext(StatementSyntax written, RuleContext context) => Levels(written)
        .SelectMany(static level => StatementOrder.From(level).Skip(1))
        .FirstOrDefault(later => AspNetNext.IsNext(later, context) || MayLeave(later)) is { } first && AspNetNext.IsNext(first, context);

    private static IEnumerable<StatementSyntax> Levels(StatementSyntax written)
    {
        for (StatementSyntax? current = written; current is not null; current = Around(current))
            yield return current;
    }

    private static IfStatementSyntax? Around(StatementSyntax statement) => (statement.Parent is BlockSyntax block ? block.Parent : statement.Parent) switch
    {
        IfStatementSyntax gate => gate,
        ElseClauseSyntax { Parent: IfStatementSyntax gate } => gate,
        _ => null,
    };

    private static bool MayLeave(StatementSyntax statement) =>
        IsJump(statement) || ExceptionSyntax.Within(statement).Any(IsJump);

    private static bool IsJump(SyntaxNode node) =>
        node is ReturnStatementSyntax or ThrowStatementSyntax or ThrowExpressionSyntax or BreakStatementSyntax or ContinueStatementSyntax or GotoStatementSyntax;

    private static bool IsResponse(ExpressionSyntax expression, RuleContext context) =>
        RuleGuards.IsOrDerivesFrom(context.TypeOf(expression), AspNetTypes.HttpResponse);
}
