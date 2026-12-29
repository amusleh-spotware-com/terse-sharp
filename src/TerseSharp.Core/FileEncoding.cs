using System.Text;
using System.Text.Unicode;

namespace TerseSharp.Core;

internal static class FileEncoding
{
    private const int WesternCodePage = 1252;

    private static readonly Encoding Machine = Strict(
        CodePagesEncodingProvider.Instance.GetEncoding(0)
        ?? CodePagesEncodingProvider.Instance.GetEncoding(WesternCodePage)
        ?? Encoding.Latin1);

    private static readonly Encoding EveryByte = Strict(Encoding.Latin1);

    public static Encoding Detect(ReadOnlySpan<byte> bytes)
    {
        if (ByteOrderMark.Detect(bytes).Length > 0 || Utf8.IsValid(bytes))
            return ByteOrderMark.EncodingOf(bytes);

        return KeepsEveryByte(Machine, bytes) ? Machine : EveryByte;
    }

    public static bool IsUnicode(Encoding encoding) => encoding is UTF8Encoding or UnicodeEncoding or UTF32Encoding;

    public static bool Same(Encoding? held, Encoding? disk) =>
        held is null || (held.CodePage == disk?.CodePage && held.Preamble.SequenceEqual(disk.Preamble));

    public static bool Holds(Encoding encoding, string text)
    {
        if (IsUnicode(encoding))
            return true;

        try
        {
            return Strict(encoding).GetByteCount(text) >= 0;
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }

    private static bool KeepsEveryByte(Encoding encoding, ReadOnlySpan<byte> bytes)
    {
        var text = encoding.GetString(bytes);

        return Holds(encoding, text) && bytes.SequenceEqual(encoding.GetBytes(text));
    }

    private static Encoding Strict(Encoding encoding)
    {
        var strict = (Encoding)encoding.Clone();

        strict.EncoderFallback = EncoderFallback.ExceptionFallback;

        return strict;
    }
}
