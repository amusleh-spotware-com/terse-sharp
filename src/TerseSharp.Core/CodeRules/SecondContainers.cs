using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SecondContainers
{
    private const string Registrations = "Microsoft.Extensions.DependencyInjection.IServiceCollection";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.FrameworkMisuse, [SyntaxKind.InvocationExpression], Built),
    ];

    private static ImmutableArray<RuleHit> Built(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "BuildServiceProvider" } access } call || IsHandedOver(call))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return !context.IsTest && IsApplicationOwn(context.SymbolOf(access.Expression))
            ? [new(RuleGuards.Shown(call) + " builds a second container with its own singletons", "resolve the service in a factory, which gets the real provider: " + RuleGuards.Shown(access.Expression) + ".AddSingleton(provider => ...)")]
            : [];
    }

    private static bool IsHandedOver(InvocationExpressionSyntax call) =>
        call.Parent is ArgumentSyntax { Parent.Parent: BaseObjectCreationExpressionSyntax }
        || call.FirstAncestorOrSelf<MethodDeclarationSyntax>()?.ReturnType.DescendantTokens().Any(static token => token.ValueText is "IServiceProvider" or "ServiceProvider") is true;

    private static bool IsApplicationOwn(ISymbol? registrations) => registrations switch
    {
        IParameterSymbol parameter => RuleGuards.IsNamed(parameter.Type, Registrations),
        IPropertySymbol { Name: "Services" } property => RuleGuards.IsNamed(property.Type, Registrations) && IsFrameworkType(property.ContainingType),
        _ => false,
    };

    private static bool IsFrameworkType(INamedTypeSymbol type) =>
        RuleGuards.FullName(type).StartsWith("Microsoft.", StringComparison.Ordinal);
}
