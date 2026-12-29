using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnjustifiedSuppression
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not AttributeSyntax attribute || !IsNamed(attribute) || IsJustified(attribute, context))
            return [];

        if (context.Model is not null && !RuleGuards.IsNamed(context.SymbolOf(attribute)?.ContainingType, "System.Diagnostics.CodeAnalysis.SuppressMessageAttribute"))
            return [];

        var code = Suppressed(attribute);

        return [new("suppresses " + (code ?? "a finding") + " without a Justification", "fix " + (code ?? "what it hides") + ", or add Justification = \"...\" that says why it does not apply here")];
    }

    private static bool IsNamed(AttributeSyntax attribute) =>
        attribute.Name.GetLastToken().ValueText is "SuppressMessage" or "SuppressMessageAttribute";

    private static bool IsJustified(AttributeSyntax attribute, RuleContext context) =>
        Arguments(attribute).FirstOrDefault(static argument => argument.NameEquals is { Name.Identifier.ValueText: "Justification" }) is { } given
        && Explains(given.Expression, context);

    private static bool Explains(ExpressionSyntax given, RuleContext context) => given is LiteralExpressionSyntax literal
        ? IsReason(literal.Token.ValueText)
        : context.Model is not null && (context.ConstantOf(given).Value is not string text || IsReason(text));

    private static bool IsReason(string text) => !text.AsSpan().IsWhiteSpace() && text is not ("<Pending>" or "null");

    private static string? Suppressed(AttributeSyntax attribute) =>
        Arguments(attribute).Skip(1).FirstOrDefault() is { NameEquals: null, Expression: LiteralExpressionSyntax { Token.ValueText: { Length: > 0 } id } }
            ? Code(id)
            : null;

    private static string Code(string id)
    {
        var end = id.IndexOf(':', StringComparison.Ordinal);

        return end < 0 ? id : id[..end];
    }

    private static SeparatedSyntaxList<AttributeArgumentSyntax> Arguments(AttributeSyntax attribute) => attribute.ArgumentList?.Arguments ?? default;
}
