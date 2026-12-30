using System.Buffers;
using System.Collections.Frozen;

namespace TerseSharp.Core;

internal ref struct WordReader(ReadOnlySpan<char> text)
{
    private const int EscapeDigits = 4;
    private static readonly SearchValues<char> Openers = SearchValues.Create("({=[<");
    private static readonly FrozenSet<string>.AlternateLookup<ReadOnlySpan<char>> Operators = FrozenSet.Create(
        StringComparer.Ordinal,
        "return", "await", "new", "throw", "in", "is", "as", "case", "else", "do", "yield", "out", "ref", "select", "by", "on", "equals", "when", "where", "and", "or", "not", "from", "let", "join", "orderby", "using", "nameof", "typeof").GetAlternateLookup<ReadOnlySpan<char>>();

    private readonly ReadOnlySpan<char> text = text;
    private int start;
    private int end;

    public readonly ReadOnlySpan<char> Current => text[start..end];

    public bool IsOpaque { get; private set; }

    public bool MoveNext()
    {
        start = Started(end);

        if (start == text.Length)
            return false;

        end = Ended(start);
        IsOpaque |= HidesALetter();

        return true;
    }

    public readonly bool TryReadExplicitName(out ReadOnlySpan<char> name)
    {
        name = default;

        if (start is 0 || text[start - 1] is not '.' || !Opens())
            return false;

        var from = Qualified(start - 1);
        name = text[from..end];

        return from < start - 1 && FollowsAType(text[..from]);
    }

    private readonly int Started(int from)
    {
        var at = from;

        while (at < text.Length && !IsStart(text[at]))
            at = char.IsAsciiDigit(text[at]) ? Ended(at) : at + 1;

        return at;
    }

    private readonly int Ended(int from)
    {
        var at = from;

        while (at < text.Length && IsPart(text[at]))
            at++;

        return at;
    }

    private readonly bool Opens()
    {
        var next = text[end..].IndexOfAnyExceptWhiteSpace();

        return next >= 0 && Openers.Contains(text[end + next]);
    }

    private readonly int Qualified(int dot)
    {
        var at = dot;

        while (at > 0)
        {
            var close = at - 1;
            var word = text[close] is '>' ? Opening(close) : at;

            at = Begun(word);

            if (at == word || at is 0 || text[at - 1] is not ('.' or ':'))
                return at;

            at -= text[at - 1] is ':' ? 2 : 1;
        }

        return at;
    }

    private readonly int Opening(int close)
    {
        var depth = 0;

        for (var at = close; at >= 0; at--)
        {
            depth += text[at] switch { '>' => 1, '<' => -1, _ => 0 };

            if (depth is 0)
                return at;
        }

        return close;
    }

    private readonly int Begun(int to)
    {
        var at = to;

        while (at > 0 && IsPart(text[at - 1]))
            at--;

        return at;
    }

    private static bool FollowsAType(ReadOnlySpan<char> before)
    {
        var last = before.LastIndexOfAnyExceptWhiteSpace();

        if (last < 0 || last == before.Length - 1)
            return false;

        if (!IsPart(before[last]))
            return before[last] is '>' or ']' or '?' or '*' or ')';

        var from = last;

        while (from > 0 && IsPart(before[from - 1]))
            from--;

        return !Operators.Contains(before[from..(last + 1)]);
    }

    private readonly bool HidesALetter() =>
        (end < text.Length && char.GetUnicodeCategory(text[end]) is UnicodeCategory.Format)
        || (start > 0 && text[start - 1] is '\\' && Escaped(text[start..end]) is { } letter && Joins(letter));

    private readonly bool Joins(char letter) =>
        IsPart(letter) || (char.GetUnicodeCategory(letter) is UnicodeCategory.Format && start > 1 && IsPart(text[start - 2]));

    private static char? Escaped(ReadOnlySpan<char> word) => word switch
    {
        ['u', .. var digits] when digits.Length >= EscapeDigits && ushort.TryParse(digits[..EscapeDigits], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code) => (char)code,
        ['U', '0', '0', '0', '0', .. var digits] when digits.Length >= EscapeDigits && ushort.TryParse(digits[..EscapeDigits], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code) => (char)code,
        _ => null,
    };

    private static bool IsStart(char character) =>
        char.IsAsciiLetter(character) || character is '_' || (character > '\u007f' && IsPart(character));

    private static bool IsPart(char character) => character <= '\u007f'
        ? char.IsAsciiLetterOrDigit(character) || character is '_'
        : char.GetUnicodeCategory(character) is <= UnicodeCategory.SpacingCombiningMark or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.ConnectorPunctuation;
}
