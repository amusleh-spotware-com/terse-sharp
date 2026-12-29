using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class RenderKeys
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "SetKey" }, ArgumentList.Arguments: [var key] } call)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return IsRenderTree(context.SymbolOf(call)) && IsNewEachTime(key.Expression, context)
            ? [new("the key " + RuleGuards.Shown(key.Expression) + " is new on every render, so the element is rebuilt and loses its state", "use the item's own id as the key, or no key") { At = key.Expression }]
            : [];
    }

    private static bool IsRenderTree(ISymbol? called) =>
        RuleGuards.IsNamed(called?.ContainingType, "Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder");

    private static bool IsNewEachTime(ExpressionSyntax key, RuleContext context) => key is BaseObjectCreationExpressionSyntax created
        ? context.TypeOf(created) is INamedTypeSymbol { TypeKind: TypeKind.Class } type && !ComparesByValue(type)
        : key.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Any(call => IsNewGuid(call, context));

    private static bool ComparesByValue(INamedTypeSymbol type) =>
        BlazorTypes.Own(type).Any(static declared => declared.SpecialType is not SpecialType.System_Object && declared.GetMembers("Equals").Any(static member => member.IsOverride));

    private static bool IsNewGuid(InvocationExpressionSyntax call, RuleContext context) =>
        CallSyntax.NameOf(call.Expression) is "NewGuid" or "CreateVersion7" && RuleGuards.IsNamed(context.SymbolOf(call)?.ContainingType, "System.Guid");
}
