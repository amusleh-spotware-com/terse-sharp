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
        var parts = Parts(Count(index.Count, Chunk), part => Kept(Part(index.Listed, part, Chunk).Span, keeps), cancellationToken);
        var kept = new WorkspacePath[parts.Sum(static part => part.Count)];
        var filled = 0;

        foreach (var part in parts)
        {
            part.CopyTo(kept, filled);
            filled += part.Count;
        }

        return kept;
    }

    public static int Count(int paths, int size) => (paths + size - 1) / size;

    private static List<WorkspacePath> Kept(ReadOnlySpan<WorkspacePath> paths, Keep keeps)
    {
        List<WorkspacePath> kept = [];

        foreach (ref readonly var path in paths)
        {
            if (keeps(path))
                kept.Add(path);
        }

        return kept;
    }
}
