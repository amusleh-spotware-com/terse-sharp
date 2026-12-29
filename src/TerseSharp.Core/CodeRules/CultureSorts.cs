using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CultureSorts
{
    private const string Comparer = "StringComparer.Ordinal";

    private const string Note = " - write StringComparer.CurrentCulture for an order a person reads";

    private static readonly FrozenSet<string> Sorting = FrozenSet.Create(
        StringComparer.Ordinal,
        nameof(Enumerable.OrderBy),
        nameof(Enumerable.OrderByDescending),
        nameof(Enumerable.ThenBy),
        nameof(Enumerable.ThenByDescending),
        nameof(Enumerable.Order),
        nameof(Enumerable.OrderDescending),
        nameof(List<>.Sort));

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.CultureDefault, [SyntaxKind.InvocationExpression], Call),
        .. CultureSortedTypes.Rules,
    ];

    public static RuleHit Hit(string subject, string fix) => new(subject + " sorts text by the current culture", fix + Note);

    public static bool TakesComparer(IMethodSymbol method) =>
        method.Parameters.Any(static parameter => RuleGuards.IsNamed(parameter.Type, "System.Collections.Generic.IComparer`1"));

    private static ImmutableArray<RuleHit> Call(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || !Sorting.Contains(StringCalls.NameOf(call)))
            return [];

        if (context.Model is not null && (!FollowsCulture(context.SymbolOf(call)) || RuleGuards.IsInQuery(call, context)))
            return [];

        return [Hit(StringCalls.NameOf(call), StringCalls.With(call, Comparer))];
    }

    private static bool FollowsCulture(ISymbol? symbol) => symbol is IMethodSymbol method && !TakesComparer(method) && SortsText(method);

    private static bool SortsText(IMethodSymbol method) => IsListSort(method) || IsTextOrder(method);

    private static bool IsListSort(IMethodSymbol method) =>
        method is { Parameters: [], ContainingType.TypeArguments: [{ SpecialType: SpecialType.System_String }] }
        && RuleGuards.IsNamed(method.ContainingType, "System.Collections.Generic.List`1");

    private static bool IsTextOrder(IMethodSymbol method) =>
        method.TypeArguments is [.., { SpecialType: SpecialType.System_String }]
        && RuleGuards.IsNamed(method.ContainingType, "System.Linq.Enumerable");
}
