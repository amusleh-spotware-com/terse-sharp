using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetSections
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.AspNetCore, [SyntaxKind.EqualsExpression, SyntaxKind.NotEqualsExpression, SyntaxKind.IsPatternExpression, SyntaxKind.CoalesceExpression], Tested),
    ];

    private static ImmutableArray<RuleHit> Tested(SyntaxNode node, RuleContext context)
    {
        if (TestedBy(node) is not { } tested || Origin(tested) is not { } call || CallSyntax.NameOf(call.Expression) is not "GetSection")
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return context.SymbolOf(call) is IMethodSymbol method && RuleGuards.IsNamed(method.ReturnType, "Microsoft.Extensions.Configuration.IConfigurationSection")
            ? [new(RuleGuards.Shown(call) + " is never null, a missing section comes back empty", "ask " + RuleGuards.Shown(tested) + ".Exists() instead")]
            : [];
    }

    private static ExpressionSyntax? TestedBy(SyntaxNode node) =>
        node is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } fallback ? ValueShapes.Bare(fallback.Left) : ValueShapes.NullTested(node);

    private static InvocationExpressionSyntax? Origin(ExpressionSyntax tested) => tested switch
    {
        InvocationExpressionSyntax call => call,
        IdentifierNameSyntax name => LocalOrigins.DeclaredOnce(name)?.Initializer?.Value as InvocationExpressionSyntax,
        _ => null,
    };
}
