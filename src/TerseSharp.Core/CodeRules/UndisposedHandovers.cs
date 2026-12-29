using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UndisposedHandovers
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.Undisposed, [SyntaxKind.InvocationExpression], Called)];

    private static ImmutableArray<RuleHit> Called(SyntaxNode node, RuleContext context) => node switch
    {
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "AddSingleton" } access, ArgumentList.Arguments: [{ Expression: BaseObjectCreationExpressionSyntax created }] } => Registered(access, created, context),
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Return" } access, ArgumentList.Arguments: [var array] } => Returned(access, array, context),
        _ => [],
    };

    private static ImmutableArray<RuleHit> Registered(MemberAccessExpressionSyntax access, BaseObjectCreationExpressionSyntax created, RuleContext context)
    {
        if (context.Model is not null && !(IsServices(access, context) && UndisposedTypes.Matters(created, context)))
            return [];

        return [new("registers a " + context.TypeOf(created)?.Name + " the container never disposes", RuleGuards.Shown(access) + "(_ => " + RuleGuards.Shown(created) + ")")];
    }

    private static bool IsServices(MemberAccessExpressionSyntax access, RuleContext context) =>
        RuleGuards.IsNamed(context.SymbolOf(access)?.ContainingType, "Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions");

    private static ImmutableArray<RuleHit> Returned(MemberAccessExpressionSyntax access, ArgumentSyntax array, RuleContext context)
    {
        if (context.Model is null)
            return LifetimeScope.Candidate;

        if (Element(access, context) is not { } element || LifetimeScope.Function(access) is not { } function || LifetimeScope.Named([function], "Clear").Any())
            return [];

        return [new("returns an array that still holds its " + element.ToDisplayString() + " references", RuleGuards.Shown(access) + "(" + array + ", clearArray: true)")];
    }

    private static ITypeSymbol? Element(MemberAccessExpressionSyntax access, RuleContext context) =>
        context.SymbolOf(access)?.ContainingType is { TypeArguments: [{ IsUnmanagedType: false, TypeKind: not TypeKind.TypeParameter } element] } pool && RuleGuards.IsNamed(pool, "System.Buffers.ArrayPool`1")
            ? element
            : null;
}
