using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnityFrameCosts
{
    private static readonly FrozenSet<string> Searchers = FrozenSet.Create(StringComparer.Ordinal, UnityTypes.Root, UnityTypes.GameObject, "UnityEngine.Resources");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.Unity, [SyntaxKind.InvocationExpression], Searched),
        new(PolicyRule.Unity, [SyntaxKind.SimpleMemberAccessExpression], MainCamera),
        new(PolicyRule.Unity, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Collected),
    ];

    private static ImmutableArray<RuleHit> Searched(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || !CallSyntax.NameOf(call.Expression).StartsWith("Find", StringComparison.Ordinal))
            return [];

        return UnityFrames.NameAround(call, context) is { } frame && (context.Model is null || IsSearch(context.SymbolOf(call)))
            ? [new(RuleGuards.Shown(call) + " searches the scene on every " + frame, "call it once in Awake and keep the result in a field") { Advisory = true }]
            : [];
    }

    private static bool IsSearch(ISymbol? method) =>
        method is IMethodSymbol { IsStatic: true, ContainingType: var owner } && Searchers.Contains(RuleGuards.FullName(owner));

    private static ImmutableArray<RuleHit> MainCamera(SyntaxNode node, RuleContext context)
    {
        if (node is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "main" } access || UnityFrames.NameAround(access, context) is not { } frame)
            return [];

        return context.Model is null || UnityTypes.IsMemberOf(context.SymbolOf(access), "UnityEngine.Camera")
            ? [new(RuleGuards.Shown(access) + " is looked up on every " + frame, "keep it in a field, set in Awake and again when the camera changes") { Advisory = true }]
            : [];
    }

    private static ImmutableArray<RuleHit> Collected(SyntaxNode node, RuleContext context)
    {
        if (node is not BaseObjectCreationExpressionSyntax created || LocalUses.VariableOf(created) is not { } local || UnityFrames.NameAround(created, context) is not { } frame)
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        return CollectionOf(created, context) is { } type && LocalUses.UsesOf(local, context).All(use => StaysHere(use, context))
            ? [new(local.Identifier.ValueText + " is a new " + type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) + " on every " + frame, "keep it in a field and call Clear() here") { Advisory = true }]
            : [];
    }

    private static INamedTypeSymbol? CollectionOf(BaseObjectCreationExpressionSyntax created, RuleContext context) =>
        (context.TypeOf(created) ?? context.ConvertedTypeOf(created)) is INamedTypeSymbol { IsReferenceType: true } type && type.ContainingNamespace.ToDisplayString() is "System.Collections.Generic"
            ? type
            : null;

    private static bool StaysHere(IdentifierNameSyntax use, RuleContext context) => use.Parent switch
    {
        MemberAccessExpressionSyntax access => access.Expression == use,
        ElementAccessExpressionSyntax or ForEachStatementSyntax => true,
        ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call } => context.SymbolOf(call)?.ContainingNamespace.ToDisplayString().StartsWith("UnityEngine", StringComparison.Ordinal) is true,
        _ => false,
    };
}
