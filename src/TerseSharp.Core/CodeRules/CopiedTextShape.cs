using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CopiedTextShape
{
    public static CodeRule Rule { get; } = new(PolicyRule.CopyToLook, [SyntaxKind.InvocationExpression], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } copy || !IsCopy(access) || !TextLook.IsRead(copy))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        if (!CutsText(copy, context) || RuleGuards.IsInQuery(copy, context))
            return [];

        return TextLook.Rewritten(copy, SpanOf(copy, access), context) is { } fix
            ? [new("builds the string " + RuleGuards.Shown(copy) + " only to read it", fix)]
            : [];
    }

    private static bool IsCopy(MemberAccessExpressionSyntax access) =>
        access.Name.Identifier.ValueText is nameof(string.Substring) or nameof(string.Trim) or nameof(string.TrimStart) or nameof(string.TrimEnd);

    private static bool CutsText(InvocationExpressionSyntax copy, RuleContext context) =>
        context.SymbolOf(copy) is IMethodSymbol { ContainingType.SpecialType: SpecialType.System_String } method
        && HasSpanTwin(method)
        && context.Resolves(SpanMembers.Owner, "AsSpan");

    private static bool HasSpanTwin(IMethodSymbol method) => method is { Name: nameof(string.Substring) } or { Parameters: [] or [{ Type.SpecialType: SpecialType.System_Char }] };

    private static string SpanOf(InvocationExpressionSyntax copy, MemberAccessExpressionSyntax access)
    {
        var text = RuleGuards.Shown(access.Expression) + ".AsSpan";
        var arguments = RuleGuards.Shown(copy.ArgumentList);

        return access.Name.Identifier.ValueText is nameof(string.Substring) ? text + arguments : text + "()." + access.Name.Identifier.ValueText + arguments;
    }
}
