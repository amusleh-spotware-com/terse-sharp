using System.Buffers;

namespace TerseSharp.Server.Dashboard;

internal static class BuiltInRead
{
    public const long LargestWholeFile = 256 * 1024;
    public const long PageCharacters = 100_000;
    public const long PageTokens = 25_000;

    private const int BufferCharacters = 16 * 1024;
    private const int LinesPerExtraToken = 4;

    public static TextSize Page { get; } = new(PageCharacters, PageTokens);

    public static bool Refuses(FileInfo file) => file.Length > LargestWholeFile;

    public static async Task<TextSize?> WholeAsync(FileInfo file, CancellationToken cancellationToken)
    {
        try
        {
            return (await MeasuredAsync(file.FullName, cancellationToken).ConfigureAwait(false)).AtMost(Page);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static async Task<TextSize> MeasuredAsync(string path, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(path, new FileStreamOptions { Options = FileOptions.Asynchronous | FileOptions.SequentialScan, Share = FileShare.ReadWrite | FileShare.Delete });
        var buffer = ArrayPool<char>.Shared.Rent(BufferCharacters);

        try
        {
            return await CountedAsync(reader, buffer, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    private static async Task<TextSize> CountedAsync(StreamReader reader, char[] buffer, CancellationToken cancellationToken)
    {
        var scan = new TokenScan();
        var (characters, lines) = (0L, 1L);

        while (await reader.ReadBlockAsync(buffer, cancellationToken).ConfigureAwait(false) is > 0 and var read)
        {
            scan.Read(buffer.AsSpan(0, read));
            characters += read;
            lines += buffer.AsSpan(0, read).Count('\n');
        }

        return new(characters, scan.Tokens + lines + (lines / LinesPerExtraToken));
    }
}
