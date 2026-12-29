using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SwallowedCallShape
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ExceptionFlow, [SyntaxKind.CatchClause], Swallowed),
    ];

    private static ImmutableArray<RuleHit> Swallowed(SyntaxNode node, RuleContext context)
    {
        if (node is not CatchClauseSyntax { Filter: null, Parent: TryStatementSyntax guard, Block.Statements: [ReturnStatementSyntax { Expression: { } answer }] } clause)
            return [];

        if (!IsFixed(answer) || !ExceptionSyntax.CatchesAll(clause, context) || OnlyCall(guard.Block) is not { } call)
            return [];

        if (clause.Block.ContainsDirectives || IsCallback(call, context) || !TryFormShape.Parsed(call, context).IsEmpty)
            return [];

        var called = RuleGuards.Shown(call.Expression);

        return [new("answers " + RuleGuards.Shown(answer) + " for every failure of " + called, "catch only the exceptions " + called + " is expected to throw, and let a bug through")];
    }

    private static bool IsFixed(ExpressionSyntax answer) => answer is LiteralExpressionSyntax
        or DefaultExpressionSyntax
        or PrefixUnaryExpressionSyntax { Operand: LiteralExpressionSyntax }
        or CollectionExpressionSyntax { Elements.Count: 0 }
        or MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Empty" };

    private static InvocationExpressionSyntax? OnlyCall(BlockSyntax block)
    {
        if (block.Statements is not ([ReturnStatementSyntax or ExpressionStatementSyntax] or [ExpressionStatementSyntax or LocalDeclarationStatementSyntax, ReturnStatementSyntax]))
            return null;

        var calls = ExceptionSyntax.Within(block)
            .OfType<InvocationExpressionSyntax>()
            .Where(static call => ExceptionSyntax.Called(call) is not "ConfigureAwait")
            .Take(2)
            .ToArray();

        return calls is [var only] ? only : null;
    }

    public static bool IsCallback(InvocationExpressionSyntax call, RuleContext context) =>
        context.SymbolOf(call) is IMethodSymbol { MethodKind: MethodKind.DelegateInvoke };
}
