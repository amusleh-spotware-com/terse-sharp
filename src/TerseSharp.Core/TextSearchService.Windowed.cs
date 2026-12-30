using System.Buffers;
using Microsoft.Win32.SafeHandles;

namespace TerseSharp.Core;

public static partial class TextSearchService
{
    private const int WindowBytes = 64 * 1024;

    private static async Task<bool> IsAbsentAsync(SafeFileHandle handle, long length, SketchedScan sketched, CancellationToken cancellationToken)
    {
        var overlap = sketched.Scan.Matcher.Overlap;

        if (length <= WindowBytes || overlap is < 0 or > WindowBytes / 2)
            return false;

        var buffer = ArrayPool<byte>.Shared.Rent(WindowBytes);

        try
        {
            return await EveryWindowAsync(new(handle, buffer.AsMemory(0, WindowBytes), overlap, length), sketched, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private readonly record struct FileWindow(SafeFileHandle Handle, Memory<byte> Buffer, int Overlap, long Length);

    private static async Task<bool> EveryWindowAsync(FileWindow window, SketchedScan sketched, CancellationToken cancellationToken)
    {
        using var canvas = SketchCanvas.For(window.Length);
        var filled = await FillAsync(window.Handle, window.Buffer, 0, cancellationToken).ConfigureAwait(false);
        var position = (long)filled;

        if (TextEncodingMark.IsWide(window.Buffer.Span[..filled]) || LooksBinary(window.Buffer.Span[..filled]))
            return false;

        while (!sketched.Scan.Matcher.MayContain(window.Buffer.Span[..filled]))
        {
            if (sketched.Ticket.IsWanted)
                canvas.Mark(window.Buffer.Span[..filled]);

            if (filled < WindowBytes)
                return IsPublished(sketched.Ticket, canvas);

            window.Buffer[^window.Overlap..].CopyTo(window.Buffer);

            var read = await FillAsync(window.Handle, window.Buffer[window.Overlap..], position, cancellationToken).ConfigureAwait(false);

            position += read;
            filled = window.Overlap + read;
        }

        return false;
    }

    private static bool IsPublished(SketchTicket ticket, SketchCanvas canvas) =>
        !ticket.IsWanted || ticket.Published(canvas.Finished()) is not null;
}
