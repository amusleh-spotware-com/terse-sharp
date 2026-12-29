using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CultureSortedTypes
{
    private const string Comparer = "StringComparer.Ordinal";

    private static readonly FrozenSet<string> Sorted = FrozenSet.Create(
        StringComparer.Ordinal,
        "System.Collections.Generic.SortedSet`1",
        "System.Collections.Generic.SortedDictionary`2",
        "System.Collections.Generic.SortedList`2");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.CultureDefault, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Creation),
        new(PolicyRule.CultureDefault, [SyntaxKind.CollectionExpression], Collection),
    ];

    private static ImmutableArray<RuleHit> Creation(SyntaxNode node, RuleContext context)
    {
        if (node is not BaseObjectCreationExpressionSyntax creation || !MayBeSorted(creation))
            return [];

        if (context.Model is not null && !FollowsCulture(creation, context))
            return [];

        return [CultureSorts.Hit(context.TypeOf(creation)?.Name ?? "", StringCalls.Rendered(Callee(creation), creation.ArgumentList?.Arguments ?? [], Comparer))];
    }

    private static ImmutableArray<RuleHit> Collection(SyntaxNode node, RuleContext context)
    {
        if (node is not CollectionExpressionSyntax collection || collection.Elements.Any(static element => element is not (ExpressionElementSyntax or SpreadElementSyntax)))
            return [];

        var type = context.ConvertedTypeOf(collection);

        if (context.Model is not null && !SortsText(type))
            return [];

        return [CultureSorts.Hit(type?.Name ?? "", Rewritten(collection, type, context))];
    }

    private static bool MayBeSorted(BaseObjectCreationExpressionSyntax creation) =>
        creation is not ObjectCreationExpressionSyntax named || named.Type.ToString().Contains("Sorted", StringComparison.Ordinal);

    private static bool FollowsCulture(BaseObjectCreationExpressionSyntax creation, RuleContext context) =>
        SortsText(context.TypeOf(creation)) && context.SymbolOf(creation) is IMethodSymbol made && !CultureSorts.TakesComparer(made);

    private static bool SortsText(ITypeSymbol? type) =>
        type is INamedTypeSymbol { TypeArguments: [{ SpecialType: SpecialType.System_String }, ..] } named && Sorted.Contains(RuleGuards.FullName(named));

    private static string Callee(BaseObjectCreationExpressionSyntax creation) =>
        creation is ObjectCreationExpressionSyntax named ? "new " + RuleGuards.Shown(named.Type) : "new";

    private static string Rewritten(CollectionExpressionSyntax collection, ITypeSymbol? type, RuleContext context) =>
        context.Compiles(LanguageFeature.CollectionArguments)
            ? "[" + string.Join(", ", collection.Elements.Select(RuleGuards.Shown).Prepend("with(" + Comparer + ")")) + "]"
            : "new " + type?.WithNullableAnnotation(NullableAnnotation.None).ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) + "(" + Comparer + ")";
}
