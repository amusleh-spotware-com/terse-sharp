using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal static class EncodedFile
{
    public static async Task<Encoding> EncodingAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return FileEncoding.Detect(await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return ByteOrderMark.EncodingOf([]);
        }
    }

    public static async Task<string> TextAsync(string path, CancellationToken cancellationToken) =>
        Text(await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false));

    [SuppressMessage("ApiDesign", "RS0030:Do not use banned APIs", Justification = "The one synchronous read of the Razor and .resx index leaves, whose callers are synchronous projections over a file set. Removing it means an async index, not a local change.")]
    public static string Text(string path) => Text(File.ReadAllBytes(path));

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
