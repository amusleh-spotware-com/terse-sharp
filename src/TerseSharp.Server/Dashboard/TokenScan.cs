namespace TerseSharp.Server.Dashboard;

internal struct TokenScan
{
    private const int PerToken = 100;
    private const int Word = 110;
    private const int LetterOfALongWord = 31;
    private const int CapitalInARow = 19;
    private const int DigitGroup = 135;
    private const int FirstMark = 58;
    private const int NextMark = 17;
    private const int Line = 120;
    private const int Symbol = 100;
    private const int OtherLetter = 25;
    private const int WideLetter = 65;
    private const int HalfOfAPair = 150;
    private const int LongWord = 9;
    private const int DigitsInAGroup = 3;

    private long cost;
    private int length;
    private CharacterKind last;

    public readonly int Tokens => (int)((cost + PerToken - 1) / PerToken);

    public void Read(ReadOnlySpan<char> text)
    {
        for (var at = 0; at < text.Length; at++)
            cost += Added(text[at], at + 1 < text.Length && char.IsAsciiLetterLower(text[at + 1]));
    }

    private int Added(char character, bool beforeLower)
    {
        var kind = CharacterKinds.Of(character);
        var added = kind switch
        {
            CharacterKind.Blank => Blank(character),
            CharacterKind.Lower or CharacterKind.Upper => Letter(kind, beforeLower),
            CharacterKind.Digit => Digit(),
            CharacterKind.Mark => last is CharacterKind.Mark ? NextMark : FirstMark,
            _ => Beyond(kind),
        };

        last = kind;

        return added;
    }

    private int Blank(char character)
    {
        length = last is CharacterKind.Blank ? length : 0;

        return character is '\n' && length++ is 0 ? Line : 0;
    }

    private int Letter(CharacterKind kind, bool beforeLower)
    {
        var starts = last switch
        {
            CharacterKind.Lower => kind is CharacterKind.Upper,
            CharacterKind.Upper => kind is CharacterKind.Upper && beforeLower,
            _ => true,
        };

        length = starts ? 1 : length + 1;

        var added = length > LongWord ? LetterOfALongWord : 0;

        return (starts, kind) switch
        {
            (true, _) => added + Word,
            (false, CharacterKind.Upper) => added + CapitalInARow,
            _ => added,
        };
    }

    private int Digit()
    {
        length = last is CharacterKind.Digit ? length : 0;

        return length++ % DigitsInAGroup is 0 ? DigitGroup : 0;
    }

    private static int Beyond(CharacterKind kind) => kind switch
    {
        CharacterKind.Wide => WideLetter,
        CharacterKind.OtherLetter => OtherLetter,
        CharacterKind.Surrogate => HalfOfAPair,
        _ => Symbol,
    };
}
