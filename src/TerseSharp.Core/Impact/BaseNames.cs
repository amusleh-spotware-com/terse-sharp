using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal readonly record struct NamedLink(string Name, bool Aliased, bool Partial);

internal static class BaseNames
{
    public static NamedLink[] Linking(SyntaxNode root, HashSet<string> wanted) =>
    [
        .. root.DescendantNodes(DeclaredNameIndex.Container).Select(node => Link(node, wanted)).OfType<NamedLink>(),
    ];

    public static bool IsDeclaring(SyntaxNode root, HashSet<string> types) => root
        .DescendantNodes(DeclaredNameIndex.Container)
        .Any(node => node is BaseTypeDeclarationSyntax type && types.Contains(type.Identifier.ValueText));

    private static NamedLink? Link(SyntaxNode node, HashSet<string> wanted) => node switch
    {
        UsingDirectiveSyntax { Alias.Name.Identifier.ValueText: var alias } directive when wanted.Contains(Outer(directive.NamespaceOrType)) => new NamedLink(alias, Aliased: true, Partial: false),
        BaseTypeDeclarationSyntax { BaseList.Types: var bases } type when bases.Any(listed => wanted.Contains(Outer(listed.Type))) => new NamedLink(type.Identifier.ValueText, Aliased: false, SurfaceSyntax.IsPartial(type)),
        _ => null,
    };

    private static string Outer(SyntaxNode name) => name switch
    {
        QualifiedNameSyntax qualified => Outer(qualified.Right),
        AliasQualifiedNameSyntax qualified => Outer(qualified.Name),
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => string.Empty,
    };
}
