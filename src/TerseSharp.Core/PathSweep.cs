using System.Buffers;

namespace TerseSharp.Core;

internal static class PathSweep
{
    private const int Chunk = 1024;
    private const int Workers = 12;

    public delegate bool Keep(in WorkspacePath path);

    public static T[] Parts<T>(int count, Func<int, T> made, CancellationToken cancellationToken)
    {
        var parts = new T[count];
        var next = -1;
        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Min(Workers, Environment.ProcessorCount), CancellationToken = cancellationToken };

        Parallel.For(0, Math.Min(Workers, count), options, _ =>
        {
            while (Interlocked.Increment(ref next) is var part && part < count)
            {
                cancellationToken.ThrowIfCancellationRequested();
                parts[part] = made(part);
            }
        });

        return parts;
    }

    public static ReadOnlyMemory<WorkspacePath> Part(ReadOnlyMemory<WorkspacePath> paths, int part, int size) =>
        paths.Slice(part * size, Math.Min(size, paths.Length - (part * size)));

    public static WorkspacePath[] Over(PathIndex index, PathFilter filter, CancellationToken cancellationToken = default) =>
        Over(index, filter.Keeps, cancellationToken);

    public static WorkspacePath[] Over(PathIndex index, Keep keeps, CancellationToken cancellationToken = default)
    {
        var scratch = ArrayPool<WorkspacePath>.Shared.Rent(index.Count);

        try
        {
            var counts = Parts(Count(index.Count, Chunk), part => Fill(Part(index.Listed, part, Chunk).Span, keeps, scratch.AsSpan(part * Chunk)), cancellationToken);

            return Joined(scratch, counts);
        }
        finally
        {
            ArrayPool<WorkspacePath>.Shared.Return(scratch, clearArray: true);
        }
    }

    public static WorkspacePath[] Kept(ReadOnlySpan<WorkspacePath> paths, Keep keeps)
    {
        var scratch = ArrayPool<WorkspacePath>.Shared.Rent(paths.Length);

        try
        {
            return Fill(paths, keeps, scratch) is > 0 and var count ? scratch.AsSpan(0, count).ToArray() : [];
        }
        finally
        {
            ArrayPool<WorkspacePath>.Shared.Return(scratch, clearArray: true);
        }
    }

    public static int Count(int paths, int size) => (paths + size - 1) / size;

    private static WorkspacePath[] Joined(WorkspacePath[] scratch, int[] counts)
    {
        var kept = new WorkspacePath[counts.Sum()];
        var filled = 0;

        for (var part = 0; part < counts.Length; part++)
        {
            scratch.AsSpan(part * Chunk, counts[part]).CopyTo(kept.AsSpan(filled));
            filled += counts[part];
        }

        return kept;
    }

    private static int Fill(ReadOnlySpan<WorkspacePath> paths, Keep keeps, Span<WorkspacePath> kept)
    {
        var count = 0;

        foreach (ref readonly var path in paths)
        {
            if (keeps(path))
                kept[count++] = path;
        }

        return count;
    }
}
