namespace TerseSharp.Server.Dashboard;

internal enum CharacterKind : byte
{
    Blank,
    Lower,
    Upper,
    Digit,
    Mark,
    Symbol,
    OtherLetter,
    Wide,
    Surrogate,
}

internal static class CharacterKinds
{
    private const char LastControl = ' ';
    private const char LastAscii = '\u007F';

    public static CharacterKind Of(char character) => character <= LastAscii ? Ascii(character) : Beyond(character);

    private static CharacterKind Ascii(char character) => character switch
    {
        >= 'a' and <= 'z' => CharacterKind.Lower,
        <= LastControl => CharacterKind.Blank,
        >= 'A' and <= 'Z' => CharacterKind.Upper,
        >= '0' and <= '9' => CharacterKind.Digit,
        _ => CharacterKind.Mark,
    };

    private static CharacterKind Beyond(char character) => character switch
    {
        < '\u00C0' => CharacterKind.Symbol,
        <= '\u024F' => CharacterKind.Lower,
        >= '\u2000' and <= '\u2BFF' => CharacterKind.Symbol,
        >= '\uD800' and <= '\uDFFF' => CharacterKind.Surrogate,
        >= '\u2E80' => CharacterKind.Wide,
        _ => CharacterKind.OtherLetter,
    };
}
