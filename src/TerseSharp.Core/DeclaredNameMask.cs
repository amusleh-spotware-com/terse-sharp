using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class DeclaredNameMask
{
    public const ulong Everything = ulong.MaxValue;

    public static ulong Pattern(ReadOnlySpan<char> query)
    {
        var mask = 0UL;

        foreach (var character in query[(query.LastIndexOf('.') + 1)..])
        {
            var bit = Bit(character);

            if (bit is Everything)
                return 0;

            mask |= bit;
        }

        return mask;
    }

    public static ulong OfName(ReadOnlySpan<char> name)
    {
        var mask = 0UL;

        foreach (var character in name)
            mask |= Bit(character);

        return mask;
    }

    public static ulong Token(SyntaxToken token) => token.ValueText.Length is 0 ? Everything : OfName(token.ValueText);

    public static ulong Tokens(SyntaxNode? node)
    {
        var mask = 0UL;

        if (node is null)
            return mask;

        foreach (var token in node.DescendantTokens())
            mask |= OfName(token.ValueText);

        return mask;
    }

    public static bool Covers(ulong name, ulong wanted) => (name & wanted) == wanted;

    public static bool AnyCovers(ulong[] names, ulong wanted)
    {
        foreach (var name in names)
        {
            if (Covers(name, wanted))
                return true;
        }

        return false;
    }

    private static ulong Bit(char character) => character switch
    {
        >= 'a' and <= 'z' => 1UL << (character - 'a'),
        >= 'A' and <= 'Z' => 1UL << (character - 'A'),
        >= '0' and <= '9' => 1UL << (26 + character - '0'),
        < '\u0080' => 0,
        _ => Everything,
    };
}
