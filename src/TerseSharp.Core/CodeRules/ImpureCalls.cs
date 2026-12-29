using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ImpureCalls
{
    private const string Created = "new";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.FunctionalCore, [SyntaxKind.SimpleMemberAccessExpression], Member),
        new(PolicyRule.FunctionalCore, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Creation),
    ];

    public static bool IsNameOnly(SyntaxNode node) =>
        node.Ancestors().Any(static ancestor => ancestor is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } });

    private static ImmutableArray<RuleHit> Member(SyntaxNode node, RuleContext context)
    {
        if (node is not MemberAccessExpressionSyntax access || !ImpureApi.MayBe(CallSyntax.NameOf(access.Expression), access.Name.Identifier.ValueText) || IsNameOnly(access))
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return context.SymbolOf(access) is { ContainingType: { } owner } and not INamedTypeSymbol and var used && ImpureApi.Find(RuleGuards.FullName(owner), used.Name) is { } api
            ? [Hit(owner.Name + "." + used.Name, api)]
            : [];
    }

    private static ImmutableArray<RuleHit> Creation(SyntaxNode node, RuleContext context)
    {
        if (node is not BaseObjectCreationExpressionSyntax created)
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return context.TypeOf(created) is INamedTypeSymbol type && !IsSeeded(type, created) && ImpureApi.Find(RuleGuards.FullName(type), Created) is { } api
            ? [Hit(Created + " " + type.Name, api)]
            : [];
    }

    private static bool IsSeeded(INamedTypeSymbol type, BaseObjectCreationExpressionSyntax created) =>
        type.Name is "Random" && created.ArgumentList?.Arguments.Count is > 0;

    private static RuleHit Hit(string used, ImpureApi api) => new("uses " + used + ", which " + api.Effect, api.Fix + " (this rule sees direct calls only)");
}
