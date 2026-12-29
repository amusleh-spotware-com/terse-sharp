using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnityBodies
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.Unity, [SyntaxKind.SimpleAssignmentExpression, SyntaxKind.AddAssignmentExpression, SyntaxKind.SubtractAssignmentExpression], Moved),
    ];

    private static ImmutableArray<RuleHit> Moved(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax { Left: MemberAccessExpressionSyntax moved } || !IsOwnPlace(moved) || UnityFrames.NameAround(node, context) is null)
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        return UnityTypes.IsMemberOf(context.SymbolOf(moved.Expression), UnityTypes.Component) && BodyBeside(node, context) is { } body
            ? [new(RuleGuards.Shown(moved) + " is written beside the " + body + ", which then misses collisions", "call " + MethodFor(moved) + " on the " + body + " in FixedUpdate") { Advisory = true }]
            : [];
    }

    private static bool IsOwnPlace(MemberAccessExpressionSyntax moved) =>
        moved.Name.Identifier.ValueText is "position" or "rotation"
        && CallSyntax.NameOf(moved.Expression) is "transform"
        && CallSyntax.ReceiverOf(moved.Expression) is null or ThisExpressionSyntax;

    private static string MethodFor(MemberAccessExpressionSyntax moved) =>
        moved.Name.Identifier.ValueText is "position" ? "MovePosition" : "MoveRotation";

    private static string? BodyBeside(SyntaxNode node, RuleContext context)
    {
        if (node.FirstAncestorOrSelf<TypeDeclarationSyntax>() is not { } type || ExceptionSyntax.Mentions(type, "isKinematic"))
            return null;

        return Required(UnityTypes.Owner(node, context)).Concat(Fetched(type, context)).FirstOrDefault(IsBody)?.Name;
    }

    private static IEnumerable<ITypeSymbol?> Required(INamedTypeSymbol? owner) => owner is null
        ? []
        : owner.GetAttributes()
            .Where(static mark => RuleGuards.IsNamed(mark.AttributeClass, "UnityEngine.RequireComponent"))
            .SelectMany(static mark => mark.ConstructorArguments)
            .Select(static argument => argument.Value as ITypeSymbol);

    private static IEnumerable<ITypeSymbol?> Fetched(TypeDeclarationSyntax type, RuleContext context) => type.DescendantNodes()
        .OfType<GenericNameSyntax>()
        .Where(static name => name is { Identifier.ValueText: "GetComponent", Parent: InvocationExpressionSyntax, TypeArgumentList.Arguments.Count: 1 })
        .Select(name => context.TypeOf(name.TypeArgumentList.Arguments[0]));

    private static bool IsBody(ITypeSymbol? type) =>
        RuleGuards.IsNamed(type, "UnityEngine.Rigidbody") || RuleGuards.IsNamed(type, "UnityEngine.Rigidbody2D");
}
