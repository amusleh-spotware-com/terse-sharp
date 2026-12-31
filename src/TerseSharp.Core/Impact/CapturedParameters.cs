using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal static class CapturedParameters
{
    public static bool Differ(MemberDeclarationSyntax? container, IEnumerable<SyntaxNode?> before, IEnumerable<SyntaxNode?> after) =>
        container is StructDeclarationSyntax { ParameterList: { } parameters }
        && !Mentioned(before, parameters).SetEquals(Mentioned(after, parameters));

    private static HashSet<string> Mentioned(IEnumerable<SyntaxNode?> members, ParameterListSyntax parameters)
    {
        HashSet<string> mentioned = [with(StringComparer.Ordinal), .. members.OfType<SyntaxNode>().SelectMany(static member => member.DescendantTokens()).Select(static token => token.ValueText)];

        mentioned.IntersectWith(parameters.Parameters.Select(static parameter => parameter.Identifier.ValueText));

        return mentioned;
    }
}
