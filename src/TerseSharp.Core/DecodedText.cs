using System.Buffers;
using System.Text;

namespace TerseSharp.Core;

internal readonly struct DecodedText(char[] buffer, int length) : IDisposable
{
    public ReadOnlySpan<char> Span => buffer.AsSpan(0, length);

    public static DecodedText Of(ReadOnlySpan<byte> content)
    {
        var encoding = TextEncodingMark.Of(content, out var mark);

        return Of(content[mark..], encoding);
    }

    public static DecodedText AsRead(ReadOnlySpan<byte> content)
    {
        var mark = ByteOrderMark.Detect(content);

        return Of(content[mark.Length..], mark.CodeUnit is 1 ? Encoding.UTF8 : ByteOrderMark.EncodingOf(content));
    }

    public static DecodedText Of(ReadOnlySpan<byte> body, Encoding encoding)
    {
        var buffer = ArrayPool<char>.Shared.Rent(encoding.GetMaxCharCount(body.Length));

        return new(buffer, encoding.GetChars(body, buffer));
    }

    public ReadOnlyMemory<char> Memory => buffer.AsMemory(0, length);

    public void Dispose() => ArrayPool<char>.Shared.Return(buffer);
}
