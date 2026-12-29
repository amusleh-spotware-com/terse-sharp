using System.Buffers;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public static partial class TextSearchService
{
    private const int StreamedChunk = 8 * 1024 * 1024;

    private const long MaxStreamedBytes = 2L * 1024 * 1024 * 1024;

    private static async Task<FileHits> InChunksAsync(FileStream stream, FileScan scan, CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(StreamedChunk);

        try
        {
            var filled = await FillAsync(stream, buffer.AsMemory(0, StreamedChunk), cancellationToken).ConfigureAwait(false);

            if (IsWideText(buffer.AsSpan(0, filled)))
                return FileHits.Oversized;

            if (LooksBinary(buffer.AsSpan(0, Math.Min(filled, BinaryProbe))))
                return FileHits.None;

            while (filled == StreamedChunk)
            {
                var held = filled - Chunk(buffer.AsSpan(0, filled), scan);

                buffer.AsSpan(filled - held, held).CopyTo(buffer);
                filled = held + await FillAsync(stream, buffer.AsMemory(held, StreamedChunk - held), cancellationToken).ConfigureAwait(false);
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
            Collected(Decode(content), scan);

        var lines = content.Count((byte)'\n');

        scan.LinesBefore += lines;
        scan.OpenLineReported &= lines is 0;
    }

    private static void Collected(string text, FileScan scan)
    {
        var span = text.AsSpan();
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
                root ??= Rooted(scan.RelativePath, text, request);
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
