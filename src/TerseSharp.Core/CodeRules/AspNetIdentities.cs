using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetIdentities
{
    private const string Identity = "ClaimsIdentity";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.AspNetCore, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Anonymous),
    ];

    private static ImmutableArray<RuleHit> Anonymous(SyntaxNode node, RuleContext context)
    {
        if (node is not BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [var claims] } created || !LifetimeScope.MayCreate(created, Identity))
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return !context.IsTest && TakesClaimsOnly(created, context) && BecomesUser(created, context)
            ? [new("the identity has no authentication type, so IsAuthenticated is false", "new ClaimsIdentity(" + RuleGuards.Shown(claims) + ", scheme), where scheme is the name of the authentication scheme") { Advisory = true }]
            : [];
    }

    private static bool TakesClaimsOnly(BaseObjectCreationExpressionSyntax created, RuleContext context) =>
        context.SymbolOf(created) is IMethodSymbol { Parameters: [{ Type: var given }], ContainingType: var type }
        && RuleGuards.IsNamed(type, "System.Security.Claims.ClaimsIdentity")
        && RuleGuards.IsNamed(given, "System.Collections.Generic.IEnumerable`1");

    private static bool BecomesUser(BaseObjectCreationExpressionSyntax created, RuleContext context) =>
        IsGivenToUser(created, context) || (LocalUses.VariableOf(created) is { } variable && LocalUses.UsesOf(variable, context).Any(use => IsGivenToUser(use, context)));

    private static bool IsGivenToUser(ExpressionSyntax identity, RuleContext context) =>
        identity.Parent is ArgumentSyntax { Parent.Parent: BaseObjectCreationExpressionSyntax user } && RuleGuards.IsNamed(context.SymbolOf(user)?.ContainingType, "System.Security.Claims.ClaimsPrincipal");
}
