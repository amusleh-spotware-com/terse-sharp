using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ChainText
{
    private const int LongestSource = 80;

    public static bool IsShort(SyntaxNode node) => node.Span.Length <= LongestSource && !node.ToString().AsSpan().ContainsAny('\r', '\n');

    public static string Called(ExpressionSyntax source, string call) => (IsShort(source) ? source.ToString() : "") + "." + call;
}
