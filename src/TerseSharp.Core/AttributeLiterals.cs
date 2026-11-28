using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class AttributeLiterals
{
    private static readonly SyntaxToken Blank = SyntaxFactory.Literal(string.Empty);
    private static readonly string[] ReservedPrefixes = ["System.", "Microsoft.CodeAnalysis", "Windows.Foundation"];

    public static SyntaxNode Masked(SyntaxNode root) =>
        root.ReplaceTokens(MemberAttributes(root).SelectMany(static attribute => attribute.DescendantTokens()).Where(IsStringLiteral), static (_, _) => Blank);

    public static AttributeSyntax[] Changed(SyntaxNode before, SyntaxNode after) =>
        [.. MemberAttributes(before).Zip(MemberAttributes(after)).Where(static pair => !pair.First.IsEquivalentTo(pair.Second)).Select(static pair => pair.Second)];

    public static bool Inert(INamedTypeSymbol? attribute)
    {
        for (var type = attribute; type is not null && !IsAttributeRoot(type); type = type.BaseType)
        {
            if (type.TypeKind is TypeKind.Error || Reserved(type.ContainingNamespace.ToDisplayString()))
                return false;
        }

        return attribute is not null;
    }

    private static bool Reserved(string space) =>
        space is "System" || (space is not "System.ComponentModel" && Prefixed(space));

    private static bool Prefixed(string space)
    {
        foreach (var prefix in ReservedPrefixes)
        {
            if (space.StartsWith(prefix, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static bool IsAttributeRoot(INamedTypeSymbol type) =>
        type is { Name: "Attribute", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } };

    private static IEnumerable<AttributeSyntax> MemberAttributes(SyntaxNode root) =>
        root.DescendantNodes(static node => node is CompilationUnitSyntax or MemberDeclarationSyntax or AttributeListSyntax)
            .OfType<AttributeSyntax>()
            .Where(static attribute => attribute.Parent is AttributeListSyntax { Parent: MemberDeclarationSyntax });

    private static bool IsStringLiteral(SyntaxToken token) =>
        token.Kind() is SyntaxKind.StringLiteralToken or SyntaxKind.SingleLineRawStringLiteralToken or SyntaxKind.MultiLineRawStringLiteralToken;
}
