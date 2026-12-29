using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EfNullCollections
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.EfCore, [SyntaxKind.EqualsExpression, SyntaxKind.NotEqualsExpression], Compared),
    ];

    private static ImmutableArray<RuleHit> Compared(SyntaxNode node, RuleContext context)
    {
        if (ValueShapes.NullTested(node) is not MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax item } tested || !EfRegions.MayHold(node))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return EfRegions.Around(node, context) is { } region && EfRegions.ReadsRow(item, region, context) && IsNavigation(tested, region, context)
            ? [new(tested + " is a collection navigation, which is never null in the database", Asked(node, tested))]
            : [];
    }

    private static bool IsNavigation(MemberAccessExpressionSyntax tested, EfRegion region, RuleContext context) =>
        ItemOf(context.TypeOf(tested)) is { } item
        && context.SymbolOf(region.Root) is IPropertySymbol { ContainingType: var owner }
        && EfNames.HasSetOf(owner, item);

    private static ITypeSymbol? ItemOf(ITypeSymbol? type) =>
        type is INamedTypeSymbol { TypeArguments: [var item] } && RuleGuards.IsOrDerivesFrom(type, "System.Collections.IEnumerable") ? item : null;

    private static string Asked(SyntaxNode node, MemberAccessExpressionSyntax tested) => node.IsKind(SyntaxKind.EqualsExpression)
        ? "drop the test, it is always false; ask !" + tested + ".Any() only if you want the rows without any"
        : "drop the test, or ask " + tested + ".Any()";
}
