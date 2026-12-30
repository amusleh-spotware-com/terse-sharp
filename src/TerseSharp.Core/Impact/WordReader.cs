namespace TerseSharp.Core.Impact;

internal ref struct WordReader(ReadOnlySpan<char> text)
{
    private const int ShortEscape = 6;
    private const int LongEscape = 10;

    private readonly ReadOnlySpan<char> text = text;
    private int position;

    public readonly bool IsUntyped
    {
        get
        {
            var rest = text[position..].TrimStart();

            return rest is ['(' or '/', ..];
        }
    }

    public bool Read(out uint hash)
    {
        hash = WordHash.Seed;

        while (position < text.Length)
        {
            if (char.IsAsciiDigit(text[position]))
                Word(ref hash);
            else if (IsPart(position))
                return Word(ref hash);
            else
                position++;

            hash = WordHash.Seed;
        }

        return false;
    }

    private bool Word(ref uint hash)
    {
        while (position < text.Length && IsPart(position))
        {
            var character = Taken();

            if (character < 0x80 || char.GetUnicodeCategory(character) is not UnicodeCategory.Format)
                hash = WordHash.Next(hash, character);
        }

        return true;
    }

    private char Taken()
    {
        var length = Escaped(position);
        var character = length is 0 ? text[position] : (char)int.Parse(text.Slice(position + length - 4, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);

        position += Math.Max(length, 1);

        return character;
    }

    private readonly bool IsPart(int at) => text[at] switch
    {
        '_' or (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') => true,
        '\\' => Escaped(at) > 0,
        < (char)0x80 => false,
        var wide => IsWide(wide),
    };

    private static bool IsWide(char character) =>
        char.IsLetterOrDigit(character) || char.GetUnicodeCategory(character) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.ConnectorPunctuation or UnicodeCategory.Format or UnicodeCategory.LetterNumber;

    private readonly int Escaped(int at) => text[at..] switch
    {
        ['\\', 'u', ..] => Hexed(at, ShortEscape),
        ['\\', 'U', ..] => Hexed(at, LongEscape),
        _ => 0,
    };

    private readonly int Hexed(int at, int length) =>
        at + length <= text.Length && !text.Slice(at + 2, length - 2).ContainsAnyExcept(HexDigits) ? length : 0;

    private static readonly System.Buffers.SearchValues<char> HexDigits = System.Buffers.SearchValues.Create("0123456789abcdefABCDEF");
}
