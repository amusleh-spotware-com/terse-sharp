using System.Buffers;
using System.IO.Pipelines;

namespace TerseSharp.Server.Reports;

internal static class TranscriptFiles
{
    private const byte LineFeed = (byte)'\n';
    private const int BufferBytes = 1024 * 1024;

    private static readonly EnumerationOptions Whole = new() { RecurseSubdirectories = true, IgnoreInaccessible = true };

    public static string[] Since(IEnumerable<string> roots, DateTimeOffset since) =>
    [
        .. roots
            .Where(Directory.Exists)
            .Select(Resolved)
            .Distinct(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase)
            .SelectMany(root => new DirectoryInfo(root).EnumerateFiles("*.jsonl", Whole))
            .Where(file => file.LastWriteTimeUtc >= since.UtcDateTime)
            .Select(file => file.FullName)
            .Order(StringComparer.Ordinal),
    ];

    public static async Task ReadAsync(string path, Action<ReadOnlyMemory<byte>, long> visit, CancellationToken cancellationToken)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var reader = PipeReader.Create(stream, new StreamPipeReaderOptions(bufferSize: BufferBytes));
        var number = 0L;

        await using (stream.ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false) is var read)
            {
                var rest = Lines(read.Buffer, visit, ref number);

                if (read.IsCompleted)
                {
                    Visit(rest, visit, number + 1);
                    break;
                }

                reader.AdvanceTo(rest.Start, rest.End);
            }

            await reader.CompleteAsync().ConfigureAwait(false);
        }
    }

    private static ReadOnlySequence<byte> Lines(ReadOnlySequence<byte> buffer, Action<ReadOnlyMemory<byte>, long> visit, ref long number)
    {
        while (buffer.PositionOf(LineFeed) is { } end)
        {
            Visit(buffer.Slice(0, end), visit, ++number);
            buffer = buffer.Slice(buffer.GetPosition(1, end));
        }

        return buffer;
    }

    private static void Visit(ReadOnlySequence<byte> line, Action<ReadOnlyMemory<byte>, long> visit, long number)
    {
        if (!line.IsEmpty)
            visit(line.IsSingleSegment ? line.First : line.ToArray(), number);
    }

    private static string Resolved(string root) =>
        Path.TrimEndingDirectorySeparator(new DirectoryInfo(Path.TrimEndingDirectorySeparator(root)).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? Path.GetFullPath(root));
}
