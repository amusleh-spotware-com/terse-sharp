using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class FinishedTaskLoop
{
    public static CodeRule Rule { get; } = new(PolicyRule.LinqWaste, [SyntaxKind.WhileStatement], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not WhileStatementSyntax { Statement: BlockSyntax body } loop || FinishedPick.FirstIn(body) is not { } pick || !OnlyDrains(loop, body, pick))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return IsTaskList(pick, context) && context.Resolves("System.Threading.Tasks.Task", nameof(Task.WhenEach))
            ? [new("asks Task.WhenAny about every remaining task again on each round", "await foreach (var " + pick.Done + " in Task.WhenEach(" + pick.Tasks.Identifier.ValueText + "))")]
            : [];
    }

    private static bool OnlyDrains(WhileStatementSyntax loop, BlockSyntax body, FinishedPick pick) =>
        RunsUntilEmpty(loop.Condition, pick) && TakesOneOut(body, pick) && !IsUsedAfter(loop, pick);

    private static bool RunsUntilEmpty(ExpressionSyntax condition, FinishedPick pick) =>
        condition is not BinaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalAndExpression or (int)SyntaxKind.LogicalOrExpression } && pick.TasksIn(condition).Any();

    private static bool TakesOneOut(BlockSyntax body, FinishedPick pick) => pick.TasksIn(body).Count() is 2 && body.Statements.Any(pick.IsRemovedBy);

    private static bool IsUsedAfter(WhileStatementSyntax loop, FinishedPick pick) =>
        loop.FirstAncestorOrSelf<MemberDeclarationSyntax>() is { } member && pick.TasksIn(member).Any(name => name.SpanStart > loop.Span.End);

    private static bool IsTaskList(FinishedPick pick, RuleContext context) =>
        context.SymbolOf(pick.Tasks) is ILocalSymbol && context.SymbolOf(pick.Call) is IMethodSymbol { ContainingType: var owner } && TaskTypes.IsTask(owner);
}
