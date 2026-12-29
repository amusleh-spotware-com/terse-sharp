using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnityThreads
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.Unity, [SyntaxKind.InvocationExpression], Pooled),
        new(PolicyRule.Unity, [SyntaxKind.AwaitExpression], Continued),
    ];

    private static ImmutableArray<RuleHit> Pooled(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: AnonymousFunctionExpressionSyntax work }, ..] } call || CallSyntax.NameOf(call.Expression) is not "Run" || ReturnsToMain(work))
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        return TaskTypes.IsTask(context.SymbolOf(call)?.ContainingType) && Used(work.DescendantNodes(), work, context) is { } used
            ? [Hit(used, " inside Task.Run, off the main thread", "read it before Task.Run and pass the value in, or write it after the await")]
            : [];
    }

    private static ImmutableArray<RuleHit> Continued(SyntaxNode node, RuleContext context)
    {
        if (node is not AwaitExpressionSyntax awaited || LeftBehind(awaited.Expression) is not { } task)
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        return AsyncScope.FunctionOf(awaited) is { } function && Used(After(awaited), function, context) is { } used
            ? [Hit(used, " after ConfigureAwait(false), which may leave the main thread", "await " + RuleGuards.Shown(task) + " without ConfigureAwait(false)")]
            : [];
    }

    private static ExpressionSyntax? LeftBehind(ExpressionSyntax awaited) =>
        awaited is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait" } access, ArgumentList.Arguments: [{ Expression.RawKind: (int)SyntaxKind.FalseLiteralExpression }] }
            ? access.Expression
            : null;

    private static IEnumerable<SyntaxNode> After(AwaitExpressionSyntax awaited)
    {
        if (awaited.FirstAncestorOrSelf<StatementSyntax>() is not { Parent: BlockSyntax block } statement)
            return [];

        SyntaxNode[] later = [.. block.Statements.SkipWhile(step => step != statement).Skip(1).SelectMany(static step => step.DescendantNodesAndSelf())];
        var end = later.OfType<AwaitExpressionSyntax>().FirstOrDefault()?.Span.End ?? int.MaxValue;

        return later.Where(part => part.SpanStart < end);
    }

    private static ExpressionSyntax? Used(IEnumerable<SyntaxNode> nodes, SyntaxNode function, RuleContext context) => nodes
        .OfType<SimpleNameSyntax>()
        .Where(name => AsyncScope.FunctionOf(name) == function && !UnityTypes.IsNameOnly(name))
        .FirstOrDefault(name => UnityTypes.IsSceneMember(context.SymbolOf(name))) is { } found
            ? UnityTypes.Whole(found)
            : null;

    private static bool ReturnsToMain(SyntaxNode work) =>
        work.DescendantNodes().Any(static node => node is SimpleNameSyntax { Identifier.ValueText: "MainThreadAsync" or "SwitchToMainThread" });

    private static RuleHit Hit(ExpressionSyntax used, string where, string fix) =>
        new("uses " + RuleGuards.Shown(used) + where, fix) { At = used };
}
