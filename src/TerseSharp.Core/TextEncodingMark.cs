using System.Text;

namespace TerseSharp.Core;

internal static class TextEncodingMark
{
    private static ReadOnlySpan<byte> Utf8 => [0xEF, 0xBB, 0xBF];

    private static ReadOnlySpan<byte> LittleEndian => [0xFF, 0xFE];

    private static ReadOnlySpan<byte> BigEndian => [0xFE, 0xFF];

    public static bool IsWide(ReadOnlySpan<byte> content) =>
        content.StartsWith(LittleEndian) || content.StartsWith(BigEndian);

    public static Encoding Of(ReadOnlySpan<byte> content, out int mark)
    {
        if (IsWide(content))
        {
            mark = LittleEndian.Length;

            return content.StartsWith(LittleEndian) ? Encoding.Unicode : Encoding.BigEndianUnicode;
        }

        mark = content.StartsWith(Utf8) ? Utf8.Length : 0;

        return Encoding.UTF8;
    }
}
