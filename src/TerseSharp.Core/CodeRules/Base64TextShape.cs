using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class Base64TextShape
{
    private const string Unpadded = "TrimEnd:=";

    private static readonly FrozenSet<string> Steps = new[] { "Replace:+-", "Replace:/_", Unpadded }.ToFrozenSet(StringComparer.Ordinal);

    public static CodeRule Rule { get; } = new(PolicyRule.ExtraCopy, [SyntaxKind.InvocationExpression], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [var bytes] } encoded || CallSyntax.NameOf(encoded.Expression) is not "ToBase64String" || !Steps.SetEquals(StepsAfter(encoded).Take(Steps.Count)))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return IsConvert(encoded, context) && context.Resolves("System.Buffers.Text.Base64Url", "EncodeToString")
            ? [new("rewrites Base64 text into its URL form with three more strings", "Base64Url.EncodeToString(" + RuleGuards.Shown(bytes) + ")")]
            : [];
    }

    private static bool IsConvert(InvocationExpressionSyntax encoded, RuleContext context) =>
        context.SymbolOf(encoded) is IMethodSymbol { ContainingType: var owner } && RuleGuards.IsNamed(owner, "System.Convert");

    private static IEnumerable<string> StepsAfter(InvocationExpressionSyntax encoded)
    {
        for (var current = encoded; current.Parent is MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax next }; current = next)
            yield return StepOf(next);
    }

    private static string StepOf(InvocationExpressionSyntax call)
    {
        var values = call.ArgumentList.Arguments.Select(static argument => argument.Expression is LiteralExpressionSyntax literal ? literal.Token.ValueText : "?");
        var step = CallSyntax.NameOf(call.Expression) + ":" + string.Concat(values);

        return step is "Replace:=" ? Unpadded : step;
    }
}
