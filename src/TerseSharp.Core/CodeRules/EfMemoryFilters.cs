using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EfMemoryFilters
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.EfCore, [SyntaxKind.InvocationExpression], Delegated),
        new(PolicyRule.EfCore, [SyntaxKind.InvocationExpression], Widened),
    ];

    private static ImmutableArray<RuleHit> Delegated(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access, ArgumentList.Arguments: [{ Expression: IdentifierNameSyntax or MemberAccessExpressionSyntax } given] } call || !EfOperators.IsTest(access.Name.Identifier.ValueText))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return LinqCalls.IsLinq(call, context) && ItemOf(given.Expression, context) is { } item && EfChains.RootOf(access.Expression, context) is { } root
            ? [new(access.Name.Identifier.ValueText + " gets " + given + " as a delegate, so every row of " + RuleGuards.Shown(root) + " is read into memory first", Expressed(given.Expression, item, context))]
            : [];
    }

    private static ImmutableArray<RuleHit> Widened(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax held } access, ArgumentList.Arguments: [{ Expression: LambdaExpressionSyntax test }] } call || !EfOperators.IsTest(access.Name.Identifier.ValueText))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return LinqCalls.IsLinq(call, context) && WidenedItem(held, context) is { } item && TranslatedTests.IsOne(test, context)
            ? [new(held + " is an IEnumerable<" + item.Name + ">, so " + access.Name.Identifier.ValueText + " filters in memory after the database sent every row", "declare " + held + " as IQueryable<" + item.Name + ">")]
            : [];
    }

    private static ITypeSymbol? ItemOf(ExpressionSyntax test, RuleContext context) =>
        context.ConvertedTypeOf(test) is INamedTypeSymbol { TypeKind: TypeKind.Delegate, TypeArguments: [var item, ..] } ? item : null;

    private static ITypeSymbol? WidenedItem(IdentifierNameSyntax held, RuleContext context)
    {
        if (context.TypeOf(held) is not INamedTypeSymbol { TypeArguments: [var item] } type || !RuleGuards.IsNamed(type, "System.Collections.Generic.IEnumerable`1"))
            return null;

        return LocalOrigins.DeclaredOnce(held)?.Initializer is { } start && EfChains.RootOf(start.Value, context) is not null ? item : null;
    }

    private static string Expressed(ExpressionSyntax test, ITypeSymbol item, RuleContext context) => context.SymbolOf(test) is IMethodSymbol
        ? "write the test as a lambda the database can run instead of passing the method " + test
        : "declare " + test + " as Expression<Func<" + item.Name + ", bool>>";
}
