using System.Buffers;
using Microsoft.Win32.SafeHandles;

namespace TerseSharp.Core;

public static partial class TextSearchService
{
    private readonly record struct SearchPlan(TextMatcher Matcher, TextSearchRequest Request, SearchNeed Need)
    {
        public static SearchPlan Of(TextSearchRequest request) => new(
            TextMatcher.Create(request.Patterns, request.Regex, request.Word),
            request,
            SearchNeed.Of(request.Patterns, request.Regex));
    }

    private static async Task<FileHits> ScanAsync(WorkspacePath file, SearchPlan plan, CancellationToken cancellationToken)
    {
        try
        {
            return await ReadAsync(file, plan, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FileHits.None;
        }
    }

    private static async Task<FileHits> ReadAsync(WorkspacePath file, SearchPlan plan, CancellationToken cancellationToken)
    {
        var ticket = SketchTicket.For(file);
        using var handle = File.OpenHandle(file.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var scan = new FileScan(file.RelativePath, plan.Matcher, plan.Request);

        if (handle.Type is not FileHandleType.RegularFile)
            return Text(await StreamedAsync(handle, cancellationToken).ConfigureAwait(false), scan);

        return RandomAccess.GetLength(handle) switch
        {
            > MaxStreamedBytes => FileHits.Oversized,
            > MaxSearchableBytes => await InChunksAsync(handle, scan, cancellationToken).ConfigureAwait(false),
            var length => await BufferedAsync(handle, (int)length, new SketchedScan(scan, ticket, plan.Need), cancellationToken).ConfigureAwait(false),
        };
    }

    private readonly record struct SketchedScan(FileScan Scan, SketchTicket Ticket, SearchNeed Need);

    private static async Task<string> StreamedAsync(SafeFileHandle handle, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(new FileStream(handle, FileAccess.Read, 0, handle.IsAsync));

        return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<FileHits> BufferedAsync(SafeFileHandle handle, int length, SketchedScan sketched, CancellationToken cancellationToken)
    {
        if (await IsAbsentAsync(handle, length, sketched, cancellationToken).ConfigureAwait(false))
            return FileHits.None;

        var wanted = Math.Max(length, 1);
        var buffer = ArrayPool<byte>.Shared.Rent(wanted);

        try
        {
            var filled = await FillAsync(handle, buffer.AsMemory(0, wanted), 0, cancellationToken).ConfigureAwait(false);

            return Matched(buffer.AsSpan(0, filled), sketched);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static async Task<int> FillAsync(SafeFileHandle handle, Memory<byte> destination, long from, CancellationToken cancellationToken)
    {
        var filled = 0;

        while (filled < destination.Length)
        {
            var read = await RandomAccess.ReadAsync(handle, destination[filled..], from + filled, cancellationToken).ConfigureAwait(false);

            if (read is 0)
                break;

            filled += read;
        }

        return filled;
    }

    private static FileHits Matched(ReadOnlySpan<byte> content, SketchedScan sketched)
    {
        if (TextEncodingMark.IsWide(content))
            return Decoded(content, sketched.Scan);

        if (LooksBinary(content))
        {
            sketched.Ticket.Unmatchable();

            return FileHits.None;
        }

        var ruledOut = sketched.Ticket.Drawn(content) is { } drawn && !sketched.Need.MayMatch(drawn);

        return ruledOut || !sketched.Scan.Matcher.MayContain(content) ? FileHits.None : Decoded(content, sketched.Scan);
    }

    private static bool LooksBinary(ReadOnlySpan<byte> content) =>
        !TextEncodingMark.IsWide(content) && content[..Math.Min(content.Length, BinaryProbe)].Contains((byte)0);

    private static FileHits Decoded(ReadOnlySpan<byte> content, FileScan scan)
    {
        using var text = DecodedText.Of(content);

        return Text(text.Span, scan);
    }

    private static FileHits Text(ReadOnlySpan<char> text, FileScan scan)
    {
        if (text[..Math.Min(text.Length, BinaryProbe)].Contains('\0'))
            return FileHits.None;

        Collected(text, scan);

        return scan.Hits();
    }
}
