using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TypedPayloadShapes
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SecurityBasics, [SyntaxKind.SimpleMemberAccessExpression], Handling),
        new(PolicyRule.SecurityBasics, [SyntaxKind.InvocationExpression], Typeless),
    ];

    private static ImmutableArray<RuleHit> Handling(SyntaxNode node, RuleContext context)
    {
        if (node is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "All" or "Auto" or "Objects" or "Arrays" } mode || CallSyntax.NameOf(mode.Expression) is not "TypeNameHandling")
            return [];

        if (!IsGiven(mode) || HasBinder(mode))
            return [];

        return context.Model is null || RuleGuards.IsNamed(context.TypeOf(mode), "Newtonsoft.Json.TypeNameHandling")
            ? [new("TypeNameHandling." + mode.Name.Identifier.ValueText + " lets the JSON choose the type to create", "keep TypeNameHandling.None, or set a SerializationBinder that allows only the types you expect")]
            : [];
    }

    private static ImmutableArray<RuleHit> Typeless(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: var owner } access } || CallSyntax.NameOf(owner) is not "Typeless")
            return [];

        return context.Model is null || RuleGuards.IsNamed(context.SymbolOf(node)?.ContainingType, "MessagePack.MessagePackSerializer+Typeless")
            ? [new("MessagePackSerializer.Typeless lets the data choose the type to create", "call MessagePackSerializer." + access.Name.Identifier.ValueText + "<T> with the type you expect")]
            : [];
    }

    private static bool IsGiven(ExpressionSyntax mode)
    {
        SyntaxNode given = mode;

        while (given.Parent is ParenthesizedExpressionSyntax or ConditionalExpressionSyntax)
            given = given.Parent;

        return given.Parent is EqualsValueClauseSyntax or ArgumentSyntax or AttributeArgumentSyntax or ArrowExpressionClauseSyntax or AssignmentExpressionSyntax;
    }

    private static bool HasBinder(SyntaxNode mode) => ValueShapes.MemberOf(mode)
        .DescendantNodes()
        .OfType<AssignmentExpressionSyntax>()
        .Any(static assignment => CallSyntax.NameOf(assignment.Left) is "SerializationBinder" or "Binder");
}
