using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EncodedTextShapes
{
    private const string Encoding = "System.Text.Encoding";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ExtraCopy, [SyntaxKind.InvocationExpression], Encoded),
        new(PolicyRule.ExtraCopy, [SyntaxKind.InvocationExpression], Decoded),
    ];

    public static bool IsEncoding(ExpressionSyntax? encoding, RuleContext context) =>
        encoding is not null && RuleGuards.IsOrDerivesFrom(context.TypeOf(encoding), Encoding);

    private static ImmutableArray<RuleHit> Encoded(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "GetBytes" } access, ArgumentList.Arguments: [{ Expression: LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } literal }] } call || CallSyntax.NameOf(access.Expression) is not "UTF8")
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return IsEncoding(access.Expression, context) && CanBeALiteral(call, context)
            ? [new("encodes the literal " + RuleGuards.Shown(literal) + " on every call", RuleGuards.Shown(literal) + "u8")]
            : [];
    }

    private static bool CanBeALiteral(InvocationExpressionSyntax call, RuleContext context) =>
        ByteViews.TakesSpan(call, context) && context.Compiles(LanguageFeature.Utf8Literal) && !RuleGuards.IsInQuery(call, context);

    private static ImmutableArray<RuleHit> Decoded(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "GetString" } access, ArgumentList.Arguments: [{ Expression: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ToArray", Expression: var bytes }, ArgumentList.Arguments: [] } }] })
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return IsEncoding(access.Expression, context) && DecodesSpans(context) && SpanOf(bytes, context) is { } span
            ? [new("copies " + RuleGuards.Shown(bytes) + " into an array only to decode it", RuleGuards.Shown(access) + "(" + span + ")")]
            : [];
    }

    private static bool DecodesSpans(RuleContext context) => context.Compilations.All(static compilation => compilation.GetTypesByMetadataName(Encoding)
        .Any(static type => type.GetMembers("GetString").Any(static member => member is IMethodSymbol { Parameters: [{ Type.Name: "ReadOnlySpan" }] })));

    private static string? SpanOf(ExpressionSyntax bytes, RuleContext context) => context.TypeOf(bytes) switch
    {
        var type when ByteViews.IsSpan(type) => RuleGuards.Shown(bytes),
        var type when ByteViews.IsMemory(type) => RuleGuards.Shown(bytes) + ".Span",
        _ => null,
    };
}
