using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class FreeName
{
    public static string Near(SyntaxNode node, string wanted) => IsTaken(node, wanted) ? wanted + "2" : wanted;

    private static bool IsTaken(SyntaxNode node, string wanted) =>
        node.FirstAncestorOrSelf<MemberDeclarationSyntax>() is { } member && member.DescendantTokens().Any(token => string.Equals(token.ValueText, wanted, StringComparison.Ordinal));
}
