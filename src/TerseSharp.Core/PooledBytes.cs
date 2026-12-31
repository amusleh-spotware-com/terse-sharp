using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Win32.SafeHandles;

namespace TerseSharp.Core;

internal readonly struct PooledBytes(byte[] buffer, int length) : IDisposable
{
    public ReadOnlySpan<byte> Span => buffer.AsSpan(0, length);

    public static ValueTask<PooledBytes> ReadAsync(string path, CancellationToken cancellationToken) =>
        OpenedAsync(path, FileShare.ReadWrite | FileShare.Delete, cancellationToken);

    public static ValueTask<PooledBytes> UnwrittenAsync(string path, CancellationToken cancellationToken) =>
        OpenedAsync(path, FileShare.Read, cancellationToken);

    private static async ValueTask<PooledBytes> OpenedAsync(string path, FileShare share, CancellationToken cancellationToken)
    {
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, share, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var length = RandomAccess.GetLength(handle);
        var buffer = Rented(length);
        var filled = 0;

        try
        {
            while (true)
            {
                var read = await RandomAccess.ReadAsync(handle, buffer.AsMemory(filled), filled, cancellationToken).ConfigureAwait(false);

                filled += read;

                if (IsWhole(read, filled, length))
                    return new(buffer, filled);

                buffer = Roomy(buffer, filled);
            }
        }
        catch
        {
            ArrayPool<byte>.Shared.Return(buffer);

            throw;
        }
    }

    [SuppressMessage("ApiDesign", "RS0030:Do not use banned APIs", Justification = "The one synchronous read of the Razor and .resx index leaves, whose callers are synchronous projections over a file set. Removing it means an async index, not a local change.")]
    public static PooledBytes Read(string path)
    {
        using var handle = File.OpenHandle(path, options: FileOptions.SequentialScan);
        var length = RandomAccess.GetLength(handle);
        var buffer = Rented(length);
        var filled = 0;

        try
        {
            while (true)
            {
                var read = RandomAccess.Read(handle, buffer.AsSpan(filled), filled);

                filled += read;

                if (IsWhole(read, filled, length))
                    return new(buffer, filled);

                buffer = Roomy(buffer, filled);
            }
        }
        catch
        {
            ArrayPool<byte>.Shared.Return(buffer);

            throw;
        }
    }

    public void Dispose() => ArrayPool<byte>.Shared.Return(buffer);

    private static bool IsWhole(int read, int filled, long length) => read is 0 || (length > 0 && filled >= length);

    private static byte[] Rented(long length) => ArrayPool<byte>.Shared.Rent(checked((int)length + 1));

    private static byte[] Roomy(byte[] buffer, int filled)
    {
        if (filled < buffer.Length)
            return buffer;

        var larger = ArrayPool<byte>.Shared.Rent(checked(buffer.Length * 2));

        buffer.CopyTo(larger, 0);
        ArrayPool<byte>.Shared.Return(buffer);

        return larger;
    }
}
