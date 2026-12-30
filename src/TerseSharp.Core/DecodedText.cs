using System.Buffers;

namespace TerseSharp.Core;

internal readonly struct DecodedText(char[] buffer, int length) : IDisposable
{
    public ReadOnlySpan<char> Span => buffer.AsSpan(0, length);

    public static DecodedText Of(ReadOnlySpan<byte> content)
    {
        var encoding = TextEncodingMark.Of(content, out var mark);
        var body = content[mark..];
        var buffer = ArrayPool<char>.Shared.Rent(encoding.GetMaxCharCount(body.Length));

        return new(buffer, encoding.GetChars(body, buffer));
    }

    public void Dispose() => ArrayPool<char>.Shared.Return(buffer);
}
