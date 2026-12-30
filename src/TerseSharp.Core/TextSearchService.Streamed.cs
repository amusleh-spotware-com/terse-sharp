using System.Buffers;
using Microsoft.CodeAnalysis;
using Microsoft.Win32.SafeHandles;

namespace TerseSharp.Core;

public static partial class TextSearchService
{
    private const int StreamedChunk = 8 * 1024 * 1024;

    private const long MaxStreamedBytes = 2L * 1024 * 1024 * 1024;

    private static async Task<FileHits> InChunksAsync(SafeFileHandle handle, FileScan scan, CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(StreamedChunk);

        try
        {
            var filled = await FillAsync(handle, buffer.AsMemory(0, StreamedChunk), 0, cancellationToken).ConfigureAwait(false);
            var position = (long)filled;

            if (TextEncodingMark.IsWide(buffer.AsSpan(0, filled)))
                return FileHits.Oversized;

            if (LooksBinary(buffer.AsSpan(0, filled)))
                return FileHits.None;

            while (filled == StreamedChunk)
            {
                var held = filled - Chunk(buffer.AsSpan(0, filled), scan);

                buffer.AsSpan(filled - held, held).CopyTo(buffer);
                filled = held + await FillAsync(handle, buffer.AsMemory(held, StreamedChunk - held), position, cancellationToken).ConfigureAwait(false);
                position += filled - held;
            }

            Scanned(buffer.AsSpan(0, filled), scan);

            return scan.Hits();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static int Chunk(ReadOnlySpan<byte> content, FileScan scan)
    {
        var whole = content.LastIndexOf((byte)'\n') is var end and >= 0 ? end + 1 : content.Length;

        Scanned(content[..whole], scan);

        return whole;
    }

    private static void Scanned(ReadOnlySpan<byte> content, FileScan scan)
    {
        if (scan.Matcher.MayContain(content))
        {
            using var text = DecodedText.Of(content);

            Collected(text.Span, scan);
        }

        var lines = content.Count((byte)'\n');

        scan.LinesBefore += lines;
        scan.OpenLineReported &= lines is 0;
    }

    private static void Collected(ReadOnlySpan<char> span, FileScan scan)
    {
        var request = scan.Request;
        var tracker = new LineTracker(scan.LinesBefore);
        var oneLine = !span.Contains('\n');
        var index = 0;
        var reported = scan.OpenLineReported ? EndOfLine(span, 0) : -1;
        SyntaxNode? root = null;

        while (index < span.Length && scan.Matcher.Next(span, index) is { At: >= 0 } match)
        {
            var at = Content(span, match);

            index = EndOfLine(span, Resumed(match, request)) + 1;

            if (at <= reported)
                continue;

            reported = EndOfLine(span, at);
            scan.Total++;
            scan.OpenLineReported = oneLine;

            if (request.CountOnly)
            {
                TallyLine(span, match, scan.Matcher, scan.Counts);
            }
            else if (scan.Found.Count < request.MaxResults)
            {
                root ??= Rooted(scan.RelativePath, span, request);
                scan.Found.Add(Format(scan.RelativePath, span, match, ref tracker, new HitContext(request, scan.Matcher, root)));
            }
        }
    }

    private sealed class FileScan(string relativePath, TextMatcher matcher, TextSearchRequest request)
    {
        public string RelativePath { get; } = relativePath;

        public TextMatcher Matcher { get; } = matcher;

        public TextSearchRequest Request { get; } = request;

        public List<LineHit> Found { get; } = [];

        public int[] Counts { get; } = request.CountOnly ? new int[request.Patterns.Length] : [];

        public int Total { get; set; }

        public int LinesBefore { get; set; }

        public bool OpenLineReported { get; set; }

        public FileHits Hits() => new(Rows(RelativePath, Found, Total, Counts, Request), Total, 0);
    }
}
