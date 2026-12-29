using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiThreads
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.UiCode, UiStarts.Lambdas, Pooled),
        new(PolicyRule.UiCode, [SyntaxKind.AddAssignmentExpression], Ticked),
        new(PolicyRule.UiCode, [SyntaxKind.AwaitExpression], Continued),
    ];

    private static ImmutableArray<RuleHit> Pooled(SyntaxNode node, RuleContext context)
    {
        if (BackgroundWork.StarterOf(node, context) is not { } starter || !UiWrites.HasAny(node))
            return [];

        return context.Model is null ? TypeFacts.Candidate : Judged(node, node, starter, context);
    }

    private static ImmutableArray<RuleHit> Ticked(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax { Right: IdentifierNameSyntax or MemberAccessExpressionSyntax } added || BackgroundWork.StarterOf(added.Right, context) is not { } starter)
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        return HandlerOf(added.Right, context) is { } handler ? Judged(added.Right, handler, starter, context) : [];
    }

    private static ImmutableArray<RuleHit> Continued(SyntaxNode node, RuleContext context)
    {
        if (node is not AwaitExpressionSyntax awaited || LeftBehind(awaited.Expression) is not { } task)
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        return ForegroundOf(awaited, context) is { } function && UiWrites.First(UiWrites.After(awaited), function, context) is { } write
            ? [new("sets " + RuleGuards.Shown(write.Left) + " after ConfigureAwait(false), off the UI thread", "await " + RuleGuards.Shown(task) + " without ConfigureAwait(false)") { At = write }]
            : [];
    }

    private static ImmutableArray<RuleHit> Judged(SyntaxNode work, SyntaxNode function, string starter, RuleContext context) =>
        !UiStarts.KeepsThread(work, context) && UiWrites.First(function.DescendantNodes(), function, context) is { } write
            ? [new("sets " + RuleGuards.Shown(write.Left) + " in " + starter + ", off the UI thread", Posted(write, context)) { At = write }]
            : [];

    private static string Posted(AssignmentExpressionSyntax write, RuleContext context) =>
        UiTypes.PostOf(context.SymbolOf(write.Left)?.ContainingType) + "(() => " + RuleGuards.Shown(write) + ")";

    private static SyntaxNode? ForegroundOf(AwaitExpressionSyntax awaited, RuleContext context) =>
        AsyncScope.FunctionOf(awaited) is { } function && BackgroundWork.StarterOf(function, context) is null ? function : null;

    private static MethodDeclarationSyntax? HandlerOf(ExpressionSyntax handler, RuleContext context) =>
        context.SymbolOf(handler)?.DeclaringSyntaxReferences is [var part, ..] && part.SyntaxTree == handler.SyntaxTree
            ? part.GetSyntax(context.Token) as MethodDeclarationSyntax
            : null;

    private static ExpressionSyntax? LeftBehind(ExpressionSyntax awaited) =>
        awaited is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait" } access, ArgumentList.Arguments: [{ Expression.RawKind: (int)SyntaxKind.FalseLiteralExpression }] }
            ? access.Expression
            : null;
}
