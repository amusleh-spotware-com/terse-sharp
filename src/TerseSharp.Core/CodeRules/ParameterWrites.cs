using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ParameterWrites
{
    public static ImmutableArray<SyntaxKind> Kinds { get; } =
    [
        SyntaxKind.SimpleAssignmentExpression, SyntaxKind.AddAssignmentExpression, SyntaxKind.SubtractAssignmentExpression,
        SyntaxKind.PostIncrementExpression, SyntaxKind.PostDecrementExpression, SyntaxKind.PreIncrementExpression, SyntaxKind.PreDecrementExpression,
    ];

    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (TargetOf(node) is not { } target || !MayOwnParameters(node) || !IsLate(node))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(target) is IPropertySymbol property && BlazorTypes.Has(property, BlazorTypes.Parameter) && IsOwned(node, property, context)
            ? [new("writes its own parameter " + property.Name + ", and the parent's next render puts the old value back", "keep the value in a private field, or raise " + property.Name + "Changed so the parent stores it") { Advisory = true }]
            : [];
    }

    private static ExpressionSyntax? TargetOf(SyntaxNode node) => node switch
    {
        AssignmentExpressionSyntax { Right: IdentifierNameSyntax { Identifier.ValueText: "__value" } } => null,
        AssignmentExpressionSyntax { Parent: not InitializerExpressionSyntax } assigned => Unqualified(assigned.Left),
        PostfixUnaryExpressionSyntax stepped => Unqualified(stepped.Operand),
        PrefixUnaryExpressionSyntax stepped => Unqualified(stepped.Operand),
        _ => null,
    };

    private static ExpressionSyntax? Unqualified(ExpressionSyntax target) =>
        target is IdentifierNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } ? target : null;

    private static bool MayOwnParameters(SyntaxNode node) => node.FirstAncestorOrSelf<ClassDeclarationSyntax>() is { } owner
        && (owner.Modifiers.Any(SyntaxKind.PartialKeyword)
            || owner.Members.OfType<PropertyDeclarationSyntax>().Any(static property => ComponentProperties.MarkersOf(property).Contains("Parameter")));

    private static bool IsLate(SyntaxNode node) => node.FirstAncestorOrSelf<MemberDeclarationSyntax>() is MethodDeclarationSyntax method
        && !IsEarly(method)
        && !IsCalledEarly(method);

    private static bool IsEarly(MethodDeclarationSyntax method) =>
        EarlyScriptCalls.IsFirstRender(method) || method.Identifier.ValueText is "SetParametersAsync" or "Dispose" or "DisposeAsync";

    private static bool IsCalledEarly(MethodDeclarationSyntax method) => method.Parent is ClassDeclarationSyntax owner && owner.Members
        .OfType<MethodDeclarationSyntax>()
        .Where(IsEarly)
        .SelectMany(static early => early.DescendantNodes().OfType<InvocationExpressionSyntax>())
        .Any(call => string.Equals(CallSyntax.NameOf(call.Expression), method.Identifier.ValueText, StringComparison.Ordinal));

    private static bool IsOwned(SyntaxNode node, IPropertySymbol property, RuleContext context) =>
        BlazorTypes.ComponentOf(node, context) is { } component
        && !BlazorTypes.Has(component, "Microsoft.AspNetCore.Components.RouteAttribute")
        && !BlazorTypes.Declares(component, property.Name + "Changed");
}
