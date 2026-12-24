using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal readonly record struct BaseLink(string Name, string[] Bases)
{
    public static BaseLink? From(SyntaxNode node) => node switch
    {
        TypeDeclarationSyntax { BaseList.Types: var types } type => new(type.Identifier.ValueText, Identifiers(types.Select(static listed => listed.Type))),
        UsingDirectiveSyntax { Alias.Name.Identifier: var alias } directive => new(alias.ValueText, Identifiers([directive.NamespaceOrType])),
        _ => null,
    };

    private static string[] Identifiers(IEnumerable<SyntaxNode> named) =>
    [
        .. named
            .SelectMany(static node => node.DescendantTokens())
            .Where(static token => token.IsKind(SyntaxKind.IdentifierToken))
            .Select(static token => token.ValueText)
            .Distinct(StringComparer.Ordinal),
    ];
}
