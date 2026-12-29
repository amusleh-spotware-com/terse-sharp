using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DateScope
{
    public static SyntaxNode Around(SyntaxNode node) => node.FirstAncestorOrSelf<MemberDeclarationSyntax>() switch
    {
        null or GlobalStatementSyntax => node.SyntaxTree.GetRoot(),
        { } member => member,
    };

    public static IEnumerable<string> Names(SyntaxNode node) =>
        Around(node).DescendantNodes().OfType<IdentifierNameSyntax>().Select(static name => name.Identifier.ValueText);

    public static bool Mentions(SyntaxNode node, FrozenSet<string> names) => Names(node).Any(names.Contains);
}
