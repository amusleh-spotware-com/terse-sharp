using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Win32.SafeHandles;

namespace TerseSharp.Core;

internal readonly struct PooledBytes(byte[] buffer, int length) : IDisposable
{
    public ReadOnlySpan<byte> Span => buffer.AsSpan(0, length);

    public static async ValueTask<PooledBytes> ReadAsync(string path, CancellationToken cancellationToken)
    {
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var buffer = Rented(handle);
        var filled = 0;

        try
        {
            while (true)
            {
                filled += await RandomAccess.ReadAsync(handle, buffer.AsMemory(filled), filled, cancellationToken).ConfigureAwait(false);

                if (filled < buffer.Length)
                    return new(buffer, filled);

                buffer = Grown(buffer);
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
        var buffer = Rented(handle);
        var filled = 0;

        try
        {
            while (true)
            {
                filled += RandomAccess.Read(handle, buffer.AsSpan(filled), filled);

                if (filled < buffer.Length)
                    return new(buffer, filled);

                buffer = Grown(buffer);
            }
        }
        catch
        {
            ArrayPool<byte>.Shared.Return(buffer);

            throw;
        }
    }

    public void Dispose() => ArrayPool<byte>.Shared.Return(buffer);

    private static byte[] Rented(SafeFileHandle handle) =>
        ArrayPool<byte>.Shared.Rent(checked((int)RandomAccess.GetLength(handle) + 1));

    private static byte[] Grown(byte[] full)
    {
        var larger = ArrayPool<byte>.Shared.Rent(checked(full.Length * 2));

        full.CopyTo(larger, 0);
        ArrayPool<byte>.Shared.Return(full);

        return larger;
    }
}
