using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class MissingAsNull
{
    private static readonly FrozenSet<string> Tables = FrozenSet.Create(
        StringComparer.Ordinal,
        "System.Collections.Generic.Dictionary`2",
        "System.Collections.Generic.IDictionary`2",
        "System.Collections.Generic.IReadOnlyDictionary`2",
        "System.Collections.Generic.SortedDictionary`2",
        "System.Collections.Concurrent.ConcurrentDictionary`2",
        "System.Collections.Immutable.ImmutableDictionary`2",
        "System.Collections.Frozen.FrozenDictionary`2");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SuspiciousCode, [SyntaxKind.EqualsExpression, SyntaxKind.NotEqualsExpression, SyntaxKind.IsPatternExpression, SyntaxKind.CoalesceExpression], NeverNull),
    ];

    private static ImmutableArray<RuleHit> NeverNull(SyntaxNode node, RuleContext context)
    {
        if (Tested(node) is not { } tested || Origin(tested, context) is not { } origin || !MayThrow(origin))
            return [];

        if (context.Model is not null && (!Throws(context.SymbolOf(origin)) || RuleGuards.IsInQuery(node, context)))
            return [];

        return [Hit(origin) with { Advisory = true }];
    }

    private static ExpressionSyntax? Tested(SyntaxNode node) =>
        node is BinaryExpressionSyntax fallback && node.IsKind(SyntaxKind.CoalesceExpression) ? ValueShapes.Bare(fallback.Left) : ValueShapes.NullTested(node);

    private static ExpressionSyntax? Origin(ExpressionSyntax tested, RuleContext context)
    {
        if (tested is not IdentifierNameSyntax name)
            return tested;

        if (LocalOrigins.DeclaredOnce(name) is not { Initializer.Value: var value } local)
            return null;

        return context.Model is null || SymbolEqualityComparer.Default.Equals(context.SymbolOf(name), context.DeclaredBy(local)) ? ValueShapes.Bare(value) : null;
    }

    private static bool MayThrow(ExpressionSyntax origin) =>
        origin is ElementAccessExpressionSyntax || (origin is InvocationExpressionSyntax call && ValueShapes.CalledName(call) is "First" or "Single" or "Last");

    private static bool Throws(ISymbol? symbol) => symbol switch
    {
        IMethodSymbol method => method.ContainingNamespace.ToDisplayString() is "System.Linq" && IsNeverNull(method.ReturnType),
        IPropertySymbol { IsIndexer: true } indexer => Tables.Contains(RuleGuards.FullName(indexer.ContainingType)) && IsNeverNull(indexer.Type),
        _ => false,
    };

    private static bool IsNeverNull(ITypeSymbol type) =>
        type is { IsReferenceType: true, NullableAnnotation: NullableAnnotation.NotAnnotated } && !RuleGuards.HasOwnEquality(type);

    private static RuleHit Hit(ExpressionSyntax origin) => origin is ElementAccessExpressionSyntax lookup
        ? new(RuleGuards.Shown(lookup) + " throws for a missing key, it never returns null", RuleGuards.Shown(lookup.Expression) + ".TryGetValue(" + RuleGuards.Shown(lookup.ArgumentList.Arguments[0]) + ", out var value)")
        : new(RuleGuards.Shown(origin) + " throws when nothing matches, it never returns null", "call " + ValueShapes.CalledName((InvocationExpressionSyntax)origin) + "OrDefault, or drop the null test");
}
