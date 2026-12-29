using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SortShapes
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.LinqWaste, [SyntaxKind.InvocationExpression], Filtered),
        new(PolicyRule.LinqWaste, [SyntaxKind.InvocationExpression], Keyed),
    ];

    private static ImmutableArray<RuleHit> Filtered(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(Enumerable.Where), Expression: InvocationExpressionSyntax sort }, ArgumentList.Arguments.Count: 1 } filter || !IsSort(sort))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return LinqCalls.IsLinq(sort, context) && IsPlainFilter(filter, context)
            ? [new("sorts items that Where then drops", FilterFirst(sort, ".Where" + RuleGuards.Shown(filter.ArgumentList)))]
            : [];
    }

    private static string FilterFirst(InvocationExpressionSyntax sort, string filter) => ChainText.IsShort(sort) ? Moved(sort, filter) : filter + " in front of the first sort of the chain";

    private static bool IsSort(ExpressionSyntax expression) => expression is InvocationExpressionSyntax sort
        && CallSyntax.NameOf(sort.Expression) is nameof(Enumerable.OrderBy) or nameof(Enumerable.OrderByDescending) or nameof(Enumerable.ThenBy) or nameof(Enumerable.ThenByDescending);

    private static bool IsPlainFilter(InvocationExpressionSyntax filter, RuleContext context) =>
        context.SymbolOf(filter) is IMethodSymbol { Parameters: [{ Type: INamedTypeSymbol { TypeArguments.Length: 2 } }] } method
        && LinqCalls.IsLinq(method)
        && QuietCode.IsPure(filter.ArgumentList, context);

    private static string Moved(ExpressionSyntax sorted, string filter) =>
        sorted is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } sort && IsSort(sort)
            ? Moved(access.Expression, filter) + "." + access.Name.Identifier.ValueText + RuleGuards.Shown(sort.ArgumentList)
            : RuleGuards.Shown(sorted) + filter;

    private static ImmutableArray<RuleHit> Keyed(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access, ArgumentList.Arguments: [var key, ..] } sort || DirectOf(access.Name.Identifier.ValueText) is not { } member || LambdaParts.From(key.Expression) is not { ReturnsItsItem: true })
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return LinqCalls.IsLinq(sort, context) && LinqCalls.Offers(context, member, 1)
            ? [new(access.Name.Identifier.ValueText + " is given the item itself as the key", ChainText.Called(access.Expression, member + "(" + string.Join(", ", sort.ArgumentList.Arguments.Skip(1).Select(RuleGuards.Shown)) + ")"))]
            : [];
    }

    private static string? DirectOf(string member) => member switch
    {
        nameof(Enumerable.OrderBy) => nameof(Enumerable.Order),
        nameof(Enumerable.OrderByDescending) => nameof(Enumerable.OrderDescending),
        _ => null,
    };
}
