using System.Buffers;
using CSharpFacts = Microsoft.CodeAnalysis.CSharp.SyntaxFacts;

namespace TerseSharp.Core;

internal static class RazorTypeArguments
{
    private static readonly SearchValues<char> NameEnds = SearchValues.Create(" ,?[]()<>");

    public static int? EndOf(string text, int open)
    {
        if (!FollowsName(text, open) || LengthOf(text.AsSpan(open)) is not { } length)
            return null;

        var arguments = text.AsSpan(open + 1, length - 1);
        var name = arguments[..arguments.IndexOfAny(NameEnds)].ToString();

        return IsType(name) && !IsClosed(text, name, new(open, length)) ? open + length : null;
    }

    private static bool FollowsName(string text, int open) =>
        open > 0 && (char.IsLetterOrDigit(text[open - 1]) || text[open - 1] is '_');

    private static int? LengthOf(ReadOnlySpan<char> text)
    {
        var depth = 0;

        for (var index = 0; index < text.Length && IsPart(text[index]); index++)
        {
            depth += text[index] switch { '<' => 1, '>' => -1, _ => 0 };

            if (depth is 0)
                return index + 1;
        }

        return null;
    }

    private static bool IsPart(char character) =>
        char.IsLetterOrDigit(character) || character is '_' or '.' or ':' || NameEnds.Contains(character);

    private static bool IsType(string name) =>
        name is [var first, ..] && (char.IsUpper(first) || CSharpFacts.IsPredefinedType(CSharpFacts.GetKeywordKind(name)));

    private static bool IsClosed(string text, string name, RazorSpan span) =>
        RazorMarkup.CloseOf(text, new RazorElement(name, string.Empty, 0, span, false, [])) != span.End;
}
