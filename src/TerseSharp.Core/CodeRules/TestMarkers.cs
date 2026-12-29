using System.Buffers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TestMarkers
{
    private static readonly SearchValues<string> Words = SearchValues.Create(
        ["Assert", "Should", "Verif", "Expect", "Receive", "Snapshot", "Must", "Check", "Ensure", "Throw", "Fail", "Approv", "Strict"],
        StringComparison.Ordinal);

    public static bool Asserts(SyntaxNode scope) => scope.DescendantNodesAndSelf().Any(IsCheck);

    public static bool Follow(StatementSyntax statement) =>
        statement.FirstAncestorOrSelf<MemberDeclarationSyntax>() is { } member
        && member.DescendantNodes().Any(node => node.SpanStart >= statement.Span.End && IsCheck(node));

    private static bool IsCheck(SyntaxNode node) => node switch
    {
        ThrowStatementSyntax or ThrowExpressionSyntax => true,
        SimpleNameSyntax name => name.Identifier.ValueText.AsSpan().ContainsAny(Words),
        _ => false,
    };
}
