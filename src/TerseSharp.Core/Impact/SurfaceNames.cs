using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal static class SurfaceNames
{
    public static bool Mentions(SyntaxNode root, string name) =>
        Written(root).Any(written => string.Equals(written.Identifier.ValueText, name, StringComparison.Ordinal));

    public static IEnumerable<SimpleNameSyntax> Written(SyntaxNode root) => root.DescendantNodes(IsSurface).OfType<SimpleNameSyntax>();

    public static string Text(MemberDeclarationSyntax member) =>
        string.Join(' ', member.DescendantTokens(node => node == member || (node is not MemberDeclarationSyntax && IsSurface(node))).Select(static token => token.Text));

    private static bool IsSurface(SyntaxNode node) => node switch
    {
        BlockSyntax or ArrowExpressionClauseSyntax => false,
        EqualsValueClauseSyntax { Parent.Parent.Parent: FieldDeclarationSyntax field } => SurfaceSyntax.IsConstant(field),
        _ => true,
    };
}
