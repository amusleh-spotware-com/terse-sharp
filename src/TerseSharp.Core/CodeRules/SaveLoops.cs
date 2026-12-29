using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SaveLoops
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.FrameworkMisuse, [SyntaxKind.InvocationExpression], Saved),
    ];

    private static ImmutableArray<RuleHit> Saved(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "SaveChanges" or "SaveChangesAsync" } access } call)
            return [];

        if (LoopOver(call) is not { } loop || !EndsRound(call, loop) || IsBatched(loop))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return RuleGuards.IsOrDerivesFrom(context.TypeOf(access.Expression), SharedContexts.DbContext) && !IsPerItem(access.Expression, loop, context)
            ? [new(RuleGuards.Shown(call) + " writes to the database once per item of the foreach", "call " + RuleGuards.Shown(call) + " once, after the loop")]
            : [];
    }

    private static ForEachStatementSyntax? LoopOver(InvocationExpressionSyntax call) =>
        ExceptionSyntax.Around(call).FirstOrDefault(Decides) is ForEachStatementSyntax loop && loop.AwaitKeyword.IsKind(SyntaxKind.None) && loop.Statement.Span.Contains(call.Span)
            ? loop
            : null;

    private static bool EndsRound(InvocationExpressionSyntax call, ForEachStatementSyntax loop) =>
        (loop.Statement is BlockSyntax { Statements: [.., var last] } ? last : loop.Statement) == call.FirstAncestorOrSelf<StatementSyntax>();

    private static bool Decides(SyntaxNode ancestor) => IsLoop(ancestor)
        || ancestor is IfStatementSyntax or TryStatementSyntax or SwitchStatementSyntax or ConditionalExpressionSyntax or SwitchExpressionSyntax;

    private static bool IsLoop(SyntaxNode node) =>
        node is CommonForEachStatementSyntax or ForStatementSyntax or WhileStatementSyntax or DoStatementSyntax;

    private static bool IsBatched(ForEachStatementSyntax loop) =>
        loop.Expression.DescendantNodesAndSelf().Any(static node => node is SimpleNameSyntax { Identifier.ValueText: "Chunk" or "GetConsumingEnumerable" })
        || loop.Statement.DescendantNodes().Any(static node => IsLoop(node) || node is IdentifierNameSyntax { Identifier.ValueText: "ChangeTracker" });

    private static bool IsPerItem(ExpressionSyntax target, ForEachStatementSyntax loop, RuleContext context) =>
        !RuleGuards.IsRepeatable(target)
        || target.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(name => context.SymbolOf(name)?.DeclaringSyntaxReferences.Any(declared => declared.SyntaxTree == loop.SyntaxTree && loop.Span.Contains(declared.Span)) is true);
}
