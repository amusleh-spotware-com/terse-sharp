using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class KeptCreations
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.KeptAlive, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Created),
        new(PolicyRule.KeptAlive, [SyntaxKind.InvocationExpression], Linked),
    ];

    private static ImmutableArray<RuleHit> Created(SyntaxNode node, RuleContext context)
    {
        if (node is not BaseObjectCreationExpressionSyntax created || !LifetimeScope.MayCreate(created, "Meter", "ActivitySource", "XmlSerializer") || !IsPerCall(created, context))
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return Rooted(created, context) is { } hit ? [hit] : [];
    }

    private static bool IsPerCall(ExpressionSyntax created, RuleContext context) =>
        LifetimeScope.Function(created) is not null && LifetimeFates.IsAbandoned(created, context);

    private static RuleHit? Rooted(BaseObjectCreationExpressionSyntax created, RuleContext context) => FullName(context.TypeOf(created)) switch
    {
        "System.Diagnostics.Metrics.Meter" => new("creates a Meter per call, and each one stays registered", "keep one: static readonly Meter Meter = " + RuleGuards.Shown(created)),
        "System.Diagnostics.ActivitySource" => new("creates an ActivitySource per call, and each one stays registered", "keep one: static readonly ActivitySource Source = " + RuleGuards.Shown(created)),
        "System.Xml.Serialization.XmlSerializer" when !IsCached(created, context) => new("loads a new assembly for this XmlSerializer on every call", "keep one: static readonly XmlSerializer Serializer = " + RuleGuards.Shown(created)),
        _ => null,
    };

    private static string FullName(ITypeSymbol? type) => type is INamedTypeSymbol named ? RuleGuards.FullName(named) : "";

    private static bool IsCached(BaseObjectCreationExpressionSyntax created, RuleContext context) =>
        context.SymbolOf(created) is not IMethodSymbol { Parameters: var parameters }
        || parameters is [{ Type.Name: "Type" }] or [{ Type.Name: "Type" }, { Type.SpecialType: SpecialType.System_String }];

    private static ImmutableArray<RuleHit> Linked(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "CreateLinkedTokenSource" } access } call || !IsPerCall(call, context))
            return [];

        if (context.Model is not null && !RuleGuards.IsNamed(context.SymbolOf(access)?.ContainingType, "System.Threading.CancellationTokenSource"))
            return [];

        return [new("never disposes the linked token source, which stays registered on its parent tokens", "using var " + (LifetimeLocal.Holding(call)?.Name ?? "linked") + " = " + RuleGuards.Shown(call))];
    }
}
