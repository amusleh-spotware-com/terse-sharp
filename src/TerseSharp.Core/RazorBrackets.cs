namespace TerseSharp.Core;

internal static class RazorBrackets
{
    public static int? EndOf(ReadOnlySpan<char> text, int open)
    {
        var depth = 0;

        for (var index = open; index < text.Length; index = LiteralEnd(text, index) ?? index + 1)
        {
            depth += Change(text[open], text[index]);

            if (depth is 0)
                return index + 1;
        }

        return null;
    }

    private static int Change(char open, char character) => (open, character) switch
    {
        _ when open == character => 1,
        ('(', ')') or ('[', ']') or ('{', '}') => -1,
        _ => 0,
    };

    private static int? LiteralEnd(ReadOnlySpan<char> text, int index) => text[index..] switch
    {
        ['/', '/', ..] => After(text, index, "\n"),
        ['/', '*', ..] => After(text, index, "*/"),
        ['"' or '\'', ..] => QuotedEnd(text, index),
        _ => null,
    };

    private static int QuotedEnd(ReadOnlySpan<char> text, int open)
    {
        var isVerbatim = open > 0 && text[open - 1] is '@';
        var index = open + 1;

        while (index < text.Length && text[index] != text[open])
            index += !isVerbatim && text[index] is '\\' ? 2 : 1;

        return Math.Min(index + 1, text.Length);
    }

    private static int After(ReadOnlySpan<char> text, int from, string terminator) =>
        text[from..].IndexOf(terminator, StringComparison.Ordinal) is >= 0 and var found ? from + found + terminator.Length : text.Length;
}
