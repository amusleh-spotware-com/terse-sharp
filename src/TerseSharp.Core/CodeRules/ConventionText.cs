using System.Buffers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ConventionText
{
    private const string OwnMember = "this.";

    private static readonly SearchValues<char> Ignored = SearchValues.Create(" \t\r\n?!");

    public static bool IsName(ReadOnlySpan<char> text) => IsMadeOf(text, []) && !char.IsDigit(text[0]);

    public static bool IsNameGlob(ReadOnlySpan<char> text) => IsMadeOf(text, "*?");

    public static bool IsTypeName(ReadOnlySpan<char> text) => IsMadeOf(text, ".+`");

    public static bool IsSameOrOld(ReadOnlySpan<char> closing, ReadOnlySpan<char> opening) =>
        closing.SequenceEqual(opening) || (closing is ['o', 'l', 'd', .. var held] && opening is ['n', 'e', 'w', .. var given] && held.SequenceEqual(given));

    public static string PathOf(ExpressionSyntax expression) =>
        Rooted(expression) is var path && path.StartsWith(OwnMember, StringComparison.Ordinal) ? path[OwnMember.Length..] : path;

    public static string Plain(SyntaxNode node)
    {
        var text = node.ToString();

        if (!text.AsSpan().ContainsAny(Ignored))
            return text;

        var kept = new char[text.Length];
        var length = 0;

        foreach (var character in text)
        {
            if (!Ignored.Contains(character))
                kept[length++] = character;
        }

        return new string(kept, 0, length);
    }

    private static string Rooted(ExpressionSyntax expression) =>
        expression.DescendantNodesAndSelf().OfType<MemberBindingExpressionSyntax>().FirstOrDefault(binding => binding.SpanStart == expression.SpanStart) is { } leading && CallSyntax.ReceiverOf(leading) is { } receiver
            ? Rooted(receiver) + Plain(expression)
            : Plain(expression);

    private static bool IsMadeOf(ReadOnlySpan<char> text, ReadOnlySpan<char> others)
    {
        foreach (var character in text)
        {
            if (!char.IsLetterOrDigit(character) && character is not '_' && !others.Contains(character))
                return false;
        }

        return !text.IsEmpty;
    }
}
