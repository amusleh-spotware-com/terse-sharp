using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class ResxDesigner
{
    public static string? Renamed(string text, string key, string newKey)
    {
        var accessor = ResxIdentifier.From(key);
        var renamed = ResxIdentifier.From(newKey);
        PropertyDeclarationSyntax[] declared = [.. CSharpSyntaxTree.ParseText(text).GetRoot().DescendantNodes().OfType<PropertyDeclarationSyntax>()];
        var taken = !string.Equals(accessor, renamed, StringComparison.Ordinal) && Array.Exists(declared, property => property.Identifier.ValueText == renamed);

        return !taken && Array.FindAll(declared, property => property.Identifier.ValueText == accessor && Lookups(property, key).Any()) is [var only]
            ? Rewritten(text, only, key, newKey, renamed)
            : null;
    }

    private static string Rewritten(string text, PropertyDeclarationSyntax property, string key, string newKey, string accessor)
    {
        var rewritten = new StringBuilder(text);

        foreach (var lookup in Lookups(property, key).OrderByDescending(token => token.SpanStart))
            Replace(rewritten, lookup, SymbolDisplay.FormatLiteral(newKey, quote: true));

        Replace(rewritten, property.Identifier, accessor);

        return rewritten.ToString();
    }

    private static void Replace(StringBuilder text, SyntaxToken token, string replacement) =>
        text.Remove(token.SpanStart, token.Span.Length).Insert(token.SpanStart, replacement);

    private static IEnumerable<SyntaxToken> Lookups(PropertyDeclarationSyntax property, string key) => property
        .DescendantTokens()
        .Where(token => token.IsKind(SyntaxKind.StringLiteralToken) && token.ValueText == key);
}
