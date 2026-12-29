using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class StreamCopyShapes
{
    public static CodeRule Rule { get; } = new(PolicyRule.ExtraCopy, [SyntaxKind.ObjectCreationExpression], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not ObjectCreationExpressionSyntax { Initializer: null, ArgumentList.Arguments: [{ Expression: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax copy } bytes }] } stream || !IsMemoryStream(stream.Type))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return StreamUse.IsOnlyRead(stream, context) && HitOf(copy, bytes, context) is { } hit ? [hit with { Advisory = true }] : [];
    }

    private static bool IsMemoryStream(TypeSyntax type) => type switch
    {
        SimpleNameSyntax name => name.Identifier.ValueText is nameof(MemoryStream),
        QualifiedNameSyntax name => IsMemoryStream(name.Right),
        _ => false,
    };

    private static RuleHit? HitOf(MemberAccessExpressionSyntax copy, InvocationExpressionSyntax bytes, RuleContext context) => (copy.Name.Identifier.ValueText, bytes.ArgumentList.Arguments) switch
    {
        ("ToArray", []) when ByteViews.IsMemory(context.TypeOf(copy.Expression)) && context.Resolves("System.IO.ReadOnlyMemoryStream") =>
            new("copies " + RuleGuards.Shown(copy.Expression) + " into an array only to read it as a stream", "new ReadOnlyMemoryStream(" + RuleGuards.Shown(copy.Expression) + ")"),
        ("GetBytes", [var text]) when IsEncodedText(copy.Expression, text.Expression, context) =>
            new("encodes all of " + RuleGuards.Shown(text) + " into an array only to read it as a stream", "new StringStream(" + RuleGuards.Shown(text) + ", " + RuleGuards.Shown(copy.Expression) + ")"),
        _ => null,
    };

    private static bool IsEncodedText(ExpressionSyntax encoding, ExpressionSyntax text, RuleContext context) =>
        EncodedTextShapes.IsEncoding(encoding, context)
        && context.TypeOf(text) is { SpecialType: SpecialType.System_String }
        && context.Resolves("System.IO.StringStream");
}
