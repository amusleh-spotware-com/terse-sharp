using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EfSorts
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.EfCore, [SyntaxKind.InvocationExpression], Unsorted),
    ];

    private static ImmutableArray<RuleHit> Unsorted(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access, ArgumentList.Arguments: [{ Expression: var key }] } call || !EfOperators.IsSort(access.Name.Identifier.ValueText))
            return [];

        if (LambdaParts.From(key) is not { } parts || !IgnoresRow(parts))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return EfOperators.RunsInDatabase(call, context) && EfChains.RootOf(access.Expression, context) is not null
            ? [new(access.Name.Identifier.ValueText + " sorts by " + RuleGuards.Shown(parts.Body) + ", which is the same for every row", Sorted(parts, context))]
            : [];
    }

    private static bool IgnoresRow(LambdaParts parts) =>
        RuleGuards.IsRepeatable(parts.Body) && !parts.Body.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(parts.IsItem);

    private static string Sorted(LambdaParts parts, RuleContext context)
    {
        if (context.TypeOf(parts.Body) is not { SpecialType: SpecialType.System_String })
            return "sort by a column of the row, or drop the call";

        var row = parts.Parameter is "_" ? "row" : parts.Parameter;

        return "name the column: " + row + " => EF.Property<object>(" + row + ", " + RuleGuards.Shown(parts.Body) + ")";
    }
}
