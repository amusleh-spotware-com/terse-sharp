using System.Buffers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace TerseSharp.Server.Dashboard;

internal static class BuiltInRead
{
    public const long LargestWholeFile = 256 * 1024;
    public const long PageCharacters = 100_000;
    public const long PageTokens = 25_000;

    private const int BufferCharacters = 16 * 1024;
    private const int LinesPerExtraToken = 4;
    private const int KeyBytes = 12;

    public static TextSize Page { get; } = new(PageCharacters, PageTokens);

    public static async Task<SeenFile?> SeenAsync(FileInfo file, bool partial, CancellationToken cancellationToken)
    {
        try
        {
            return (file.Length > LargestWholeFile, partial) switch
            {
                (true, true) => new(Key(PathBoundary.RealPath(file.FullName), string.Create(CultureInfo.InvariantCulture, $"{file.Length}-{file.LastWriteTimeUtc.Ticks}")), file.Length, file.Length),
                (true, false) => null,
                _ => await MeasuredAsync(file.FullName, cancellationToken).ConfigureAwait(false),
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string Key(string path, string version) =>
        Convert.ToHexStringLower(SHA256.HashData(MemoryMarshal.AsBytes($"{(OperatingSystem.IsLinux() ? path : path.ToUpperInvariant())}\n{version}".AsSpan())).AsSpan(0, KeyBytes));

    private static async Task<SeenFile> MeasuredAsync(string path, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(path, new FileStreamOptions { Options = FileOptions.Asynchronous | FileOptions.SequentialScan, Share = FileShare.ReadWrite | FileShare.Delete });
        using var content = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<char>.Shared.Rent(BufferCharacters);

        try
        {
            var size = await CountedAsync(reader, buffer, content, cancellationToken).ConfigureAwait(false);

            return new(Key(PathBoundary.RealPath(path), Convert.ToHexStringLower(content.GetHashAndReset())), size.Characters, size.Tokens);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    private static async Task<TextSize> CountedAsync(StreamReader reader, char[] buffer, IncrementalHash content, CancellationToken cancellationToken)
    {
        var scan = new TokenScan();
        var (characters, lines) = (0L, 1L);

        while (await reader.ReadBlockAsync(buffer, cancellationToken).ConfigureAwait(false) is > 0 and var read)
        {
            scan.Read(buffer.AsSpan(0, read));
            content.AppendData(MemoryMarshal.AsBytes(buffer.AsSpan(0, read)));
            characters += read;
            lines += buffer.AsSpan(0, read).Count('\n');
        }

        return new(characters, scan.Tokens + lines + (lines / LinesPerExtraToken));
    }
}
