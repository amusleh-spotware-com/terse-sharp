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

    public static async Task<string> TextAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var copy = new MemoryStream();

        await stream.CopyToAsync(copy, cancellationToken).ConfigureAwait(false);

        return Text(copy.GetBuffer().AsSpan(0, (int)copy.Length));
    }

    public static async Task<SourceText> SourceAsync(string path, CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);

        return SourceText.From(bytes, bytes.Length, FileEncoding.Detect(bytes));
    }

    private static string Text(ReadOnlySpan<byte> bytes) =>
        FileEncoding.Detect(bytes).GetString(bytes[ByteOrderMark.Detect(bytes).Length..]);
}
