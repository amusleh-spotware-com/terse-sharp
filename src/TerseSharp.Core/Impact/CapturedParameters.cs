using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal static class CapturedParameters
{
    public static bool MayMove(MemberDeclarationSyntax? container, IEnumerable<SyntaxNode?> members) => container switch
    {
        StructDeclarationSyntax { ParameterList: { } parameters } => Mentions(members, parameters),
        StructDeclarationSyntax type => type.Modifiers.Any(SyntaxKind.PartialKeyword) && members.Any(static member => member is not null),
        _ => false,
    };

    private static bool Mentions(IEnumerable<SyntaxNode?> members, ParameterListSyntax parameters) => members
        .OfType<SyntaxNode>()
        .SelectMany(static member => member.DescendantTokens())
        .Any(token => token.IsKind(SyntaxKind.IdentifierToken) && parameters.Parameters.Any(parameter => string.Equals(parameter.Identifier.ValueText, token.ValueText, StringComparison.Ordinal)));
}
