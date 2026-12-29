using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CatchAllShape
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.CatchAll, [SyntaxKind.CatchClause], Unfiltered),
    ];

    public static string Head(CatchClauseSyntax clause) => clause.Declaration is null ? "catch" : "catch (Exception)";

    private static ImmutableArray<RuleHit> Unfiltered(SyntaxNode node, RuleContext context)
    {
        if (node is not CatchClauseSyntax { Filter: null, Block.Statements.Count: > 0 } clause)
            return [];

        if (!ExceptionSyntax.CatchesAll(clause, context) || HandsOver(clause) || GuardsCallback(clause, context))
            return [];

        return [new(Head(clause) + " handles every failure, bugs included", "catch the types this block can handle, or add a when filter that names them")];
    }

    private static bool GuardsCallback(CatchClauseSyntax clause, RuleContext context) =>
        clause.Parent is TryStatementSyntax guard
        && ExceptionSyntax.Within(guard.Block).OfType<InvocationExpressionSyntax>().ToArray() is [_, ..] calls
        && calls.All(call => SwallowedCallShape.IsCallback(call, context));

    private static bool HandsOver(CatchClauseSyntax clause) => ExceptionSyntax.Throws(clause)
        || CaughtValue.IsHandedOver(clause)
        || ExceptionSyntax.Within(clause.Block)
            .OfType<InvocationExpressionSyntax>()
            .Any(static call => ExceptionSyntax.Called(call) is "Throw" or "SetException" or "TrySetException" or "FailFast");
}
