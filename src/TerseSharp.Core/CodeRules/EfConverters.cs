using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EfConverters
{
    private const string Comparer = "ValueComparer";

    private static readonly FrozenSet<string> Mutable = FrozenSet.Create(
        StringComparer.Ordinal,
        "List", "IList", "ICollection", "Collection", "ObservableCollection", "HashSet", "ISet", "SortedSet", "Dictionary", "IDictionary", "SortedDictionary");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.EfCore, [SyntaxKind.InvocationExpression], Uncompared),
    ];

    private static ImmutableArray<RuleHit> Uncompared(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "HasConversion" } access } call || !EfPropertyChain.Stands(call, "Metadata") || MentionsComparer(call))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        if (EfPropertyChain.StoredType(access, context) is not { } stored || !IsMutable(stored) || EfNames.IsGenerated(node))
            return [];

        return context.SymbolOf(call) is IMethodSymbol method && !TakesComparer(method)
            ? [Hit(EfPropertyChain.NameOf(call), stored.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat))]
            : [];
    }

    private static RuleHit Hit(string property, string type) => new(
        property + " is a mutable " + type + " with a converter and no comparer, so an added item is not saved",
        "pass a ValueComparer<" + type + "> that compares and copies the items beside the converter");

    private static bool MentionsComparer(InvocationExpressionSyntax call) => ValueShapes.MemberOf(call)
        .DescendantNodes()
        .OfType<SimpleNameSyntax>()
        .Any(static name => name.Identifier.ValueText.Contains(Comparer, StringComparison.Ordinal));

    private static bool IsMutable(ITypeSymbol type) => Mutable.Contains(type.Name)
        && type.ContainingNamespace?.ToDisplayString() is "System.Collections.Generic" or "System.Collections.ObjectModel";

    private static bool TakesComparer(IMethodSymbol method) => method.TypeArguments.Any(IsComparer)
        || method.Parameters.Any(static parameter => IsComparer(parameter.Type))
        || method.Parameters is [_, { Type.Name: nameof(Type) }, ..];

    private static bool IsComparer(ITypeSymbol type) =>
        RuleGuards.IsOrDerivesFrom(type, "Microsoft.EntityFrameworkCore.ChangeTracking." + Comparer);
}
