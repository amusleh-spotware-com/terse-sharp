using System.Text;

namespace TerseSharp.Core;

internal static class CharacterReferences
{
    private const string Opening = "&#";

    public static bool HideALetter(ReadOnlySpan<char> text)
    {
        var rest = text;

        while (rest.IndexOf(Opening, StringComparison.Ordinal) is var at and >= 0)
        {
            rest = rest[(at + Opening.Length)..];

            if (rest.IndexOf(';') is var end and > 0 && IsLetter(rest[..end]))
                return true;
        }

        return false;
    }

    private static bool IsLetter(ReadOnlySpan<char> number) => Rune.TryCreate(Code(number), out var letter)
        && Rune.GetUnicodeCategory(letter) is <= UnicodeCategory.SpacingCombiningMark or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.ConnectorPunctuation or UnicodeCategory.Format;

    private static int Code(ReadOnlySpan<char> number)
    {
        var isHexadecimal = number is ['x' or 'X', ..];

        return int.TryParse(isHexadecimal ? number[1..] : number, isHexadecimal ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out var code) ? code : -1;
    }
}
