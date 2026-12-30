using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal readonly record struct NamedLink(string Name, bool Aliased);

internal static class BaseNames
{
    public static NamedLink[] Linking(SyntaxNode root, HashSet<string> wanted) =>
    [
        .. root.DescendantNodes(DeclaredNameIndex.Container).Select(node => Link(node, wanted)).OfType<NamedLink>(),
    ];

    private static NamedLink? Link(SyntaxNode node, HashSet<string> wanted) => node switch
    {
        UsingDirectiveSyntax { Alias.Name.Identifier.ValueText: var alias } directive when wanted.Contains(Outer(directive.NamespaceOrType)) => new NamedLink(alias, Aliased: true),
        BaseTypeDeclarationSyntax { BaseList.Types: var bases } type when bases.Any(listed => wanted.Contains(Outer(listed.Type))) => new NamedLink(type.Identifier.ValueText, Aliased: false),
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
