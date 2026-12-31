namespace TerseSharp.Core;

internal static class RazorValueEnd
{
    public static int OfUnquoted(ReadOnlySpan<char> text, int from)
    {
        var index = from;

        while (index < text.Length && !IsPast(text[index..]))
            index = OfPart(text, index);

        return index;
    }

    public static int OfPart(ReadOnlySpan<char> text, int index) =>
        text[index] is '@' ? OfExpression(text, index + 1) : index + 1;

    private static bool IsPast(ReadOnlySpan<char> rest) =>
        char.IsWhiteSpace(rest[0]) || rest is ['>', ..] or ['/', '>', ..];

    private static int OfExpression(ReadOnlySpan<char> text, int from) => text[from..] switch
    {
        ['@', ..] => from + 1,
        ['(', ..] => RazorBrackets.EndOf(text, from) ?? from,
        _ => OfImplicit(text, from),
    };

    private static int OfImplicit(ReadOnlySpan<char> text, int from)
    {
        var end = OfName(text, from);

        if (text[from..end] is "await")
            end = OfName(text, end + Math.Max(text[end..].IndexOfAnyExceptWhiteSpace(), 0));

        while (end > from && OfLink(text, end) is { } next)
            end = next;

        return end;
    }

    private static int? OfLink(ReadOnlySpan<char> text, int from)
    {
        var at = text[from..] is ['!', ..] ? from + 1 : from;

        return text[at..] switch
        {
            ['(' or '[', ..] => RazorBrackets.EndOf(text, at),
            ['?', '[', ..] => RazorBrackets.EndOf(text, at + 1),
            ['.', ..] => OfMember(text, at + 1),
            ['?', '.', ..] => OfMember(text, at + 2),
            _ => null,
        };
    }

    private static int? OfMember(ReadOnlySpan<char> text, int from) =>
        OfName(text, from) is var end && end > from ? end : null;

    private static int OfName(ReadOnlySpan<char> text, int from)
    {
        var end = from;

        while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] is '_'))
            end++;

        return end;
    }
}
