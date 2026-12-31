using System.Text;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal sealed class ReservedFiles : IDisposable
{
    private const int Attempts = 4;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(20);
    private readonly Dictionary<string, FileStream> open;
    private readonly Dictionary<string, FileStamp> written = [with(PathBoundary.Comparer)];

    private ReservedFiles(Dictionary<string, FileStream> open) => this.open = open;

    public static async Task<ReservedFiles?> OfAsync(IReadOnlyCollection<string> paths, CancellationToken cancellationToken)
    {
        var reserved = new ReservedFiles([with(paths.Count, PathBoundary.Comparer)]);
        var isComplete = false;

        try
        {
            isComplete = await reserved.TakeAsync(paths.Where(File.Exists), cancellationToken).ConfigureAwait(false);

            return isComplete ? reserved : null;
        }
        finally
        {
            if (!isComplete)
                reserved.Dispose();
        }
    }

    private async Task<bool> TakeAsync(IEnumerable<string> paths, CancellationToken cancellationToken)
    {
        foreach (var path in paths)
        {
            if (await OpenedAsync(path, cancellationToken).ConfigureAwait(false) is not { } stream)
                return false;

            open[path] = stream;
        }

        return true;
    }

    public void Write(string path, SourceText text, Encoding encoding)
    {
        var stream = open.Remove(path, out var held) ? held : new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);

        using var writer = new StreamWriter(stream, encoding);

        written[path] = FileStamp.Missing;
        stream.SetLength(0);
        text.Write(writer);
        writer.Flush();
        written[path] = new(File.GetLastWriteTimeUtc(stream.SafeFileHandle).Ticks, stream.Length);
    }

    public FileStamp? StampOf(string path) => written.TryGetValue(path, out var stamp) ? stamp : null;

    public void Dispose()
    {
        foreach (var stream in open.Values)
            stream.Dispose();

        open.Clear();
    }

    private static async Task<FileStream?> OpenedAsync(string path, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            if (Opened(path) is { } stream)
                return stream;

            if (attempt is Attempts)
                return null;

            await Task.Delay(Pause * attempt, cancellationToken).ConfigureAwait(false);
        }
    }

    private static FileStream? Opened(string path)
    {
        try
        {
            return new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
