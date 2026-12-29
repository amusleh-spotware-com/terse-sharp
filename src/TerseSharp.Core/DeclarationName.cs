using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class DeclarationName
{
    public static string Of(SyntaxNode node) => node.AncestorsAndSelf()
        .Select(Name)
        .OfType<string>()
        .Reverse()
        .DefaultIfEmpty("<file>")
        .Aggregate((outer, inner) => string.Create(CultureInfo.InvariantCulture, $"{outer}.{inner}"));

    public static bool IsNamed(SyntaxNode node) => Name(node) is not null;

    private static string? Name(SyntaxNode node) => node switch
    {
        BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
        MethodDeclarationSyntax method => method.Identifier.ValueText,
        PropertyDeclarationSyntax property => property.Identifier.ValueText,
        ConstructorDeclarationSyntax constructor => constructor.Identifier.ValueText,
        VariableDeclaratorSyntax declared => declared.Identifier.ValueText,
        _ => null,
    };
}
