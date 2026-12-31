using System.Buffers;
using System.Text;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal static class EncodedFile
{
    public static async Task<Encoding> EncodingAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            using var content = await PooledBytes.UnwrittenAsync(path, cancellationToken).ConfigureAwait(false);

            return FileEncoding.Detect(content.Span);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return ByteOrderMark.EncodingOf([]);
        }
    }

    public static async Task<string> TextAsync(string path, CancellationToken cancellationToken)
    {
        using var content = await PooledBytes.UnwrittenAsync(path, cancellationToken).ConfigureAwait(false);

        return Text(content.Span);
    }

    public static string Text(string path)
    {
        using var content = PooledBytes.Read(path);

        return Text(content.Span);
    }

    public static async Task<string> TextAsync(Stream stream, CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(stream.CanSeek ? checked((int)stream.Length + 1) : MinimumBuffer);

        try
        {
            var filled = 0;

            while (await stream.ReadAsync(buffer.AsMemory(filled), cancellationToken).ConfigureAwait(false) is var read and > 0)
            {
                filled += read;
                buffer = filled == buffer.Length ? Grown(buffer) : buffer;
            }

            return Text(buffer.AsSpan(0, filled));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private const int MinimumBuffer = 16 * 1024;

    private static byte[] Grown(byte[] buffer)
    {
        var larger = ArrayPool<byte>.Shared.Rent(checked(buffer.Length * 2));

        buffer.CopyTo(larger, 0);
        ArrayPool<byte>.Shared.Return(buffer);

        return larger;
    }

    public static async Task<SourceText> SourceAsync(string path, CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);

        return SourceText.From(bytes, bytes.Length, FileEncoding.Detect(bytes));
    }

    private static string Text(ReadOnlySpan<byte> bytes) =>
        FileEncoding.Detect(bytes).GetString(bytes[ByteOrderMark.Detect(bytes).Length..]);
}
