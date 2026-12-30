using System.Buffers;
using System.Text;
using System.Text.Unicode;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal static class WordSource
{
    public static async ValueTask<FileWords> OfAsync(Document document, WordTable table, CancellationToken cancellationToken)
    {
        if (!document.TryGetText(out _) && document.FilePath is { Length: > 0 } path && await OnDiskAsync(path, table, cancellationToken).ConfigureAwait(false) is { } read)
            return read;

        var version = await document.GetTextVersionAsync(cancellationToken).ConfigureAwait(false);
        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);

        return Of(text, table, version);
    }

    public static async ValueTask<FileWords?> OnDiskAsync(string path, WordTable table, CancellationToken cancellationToken)
    {
        try
        {
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var version = VersionStamp.Create(File.GetLastWriteTimeUtc(handle));
            var bytes = ArrayPool<byte>.Shared.Rent((int)RandomAccess.GetLength(handle) + 1);

            try
            {
                var length = await RandomAccess.ReadAsync(handle, bytes, 0, cancellationToken).ConfigureAwait(false);

                return length < bytes.Length ? Of(bytes.AsSpan(0, length), table, version) : null;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(bytes);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static FileWords? Of(ReadOnlySpan<byte> bytes, WordTable table, VersionStamp version)
    {
        var content = bytes.StartsWith(Encoding.UTF8.Preamble) ? bytes[Encoding.UTF8.Preamble.Length..] : bytes;

        if (bytes is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..] or [0, 0, 0xFE, 0xFF, ..] || !Utf8.IsValid(content))
            return null;

        var characters = ArrayPool<char>.Shared.Rent(content.Length);

        try
        {
            return FileWords.From(characters.AsSpan(0, Encoding.UTF8.GetChars(content, characters)), table, version);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(characters);
        }
    }

    private static FileWords Of(SourceText text, WordTable table, VersionStamp version)
    {
        var characters = ArrayPool<char>.Shared.Rent(text.Length);

        try
        {
            text.CopyTo(0, characters, 0, text.Length);

            return FileWords.From(characters.AsSpan(0, text.Length), table, version);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(characters);
        }
    }
}
