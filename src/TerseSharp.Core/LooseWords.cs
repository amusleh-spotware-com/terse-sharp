using System.Collections.Concurrent;

namespace TerseSharp.Core;

internal sealed class LooseWords(WordTable table)
{
    private readonly ConcurrentDictionary<string, Entry> entries = new(PathBoundary.Comparer);

    public async Task<string[]> NamingAsync(string[] paths, Func<WordTable, WordSet?> wanted, CancellationToken cancellationToken)
    {
        var words = new FileWords?[paths.Length];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, paths.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) => words[index] = await OfAsync(paths[index], token).ConfigureAwait(false)).ConfigureAwait(false);

        return wanted(table) is { } names
            ? [.. paths.Where((_, index) => words[index] is not { } held || held.MayHold(names))]
            : paths;
    }

    private async ValueTask<FileWords?> OfAsync(string path, CancellationToken cancellationToken)
    {
        var stamp = FileStamp.Of(path);

        if (entries.TryGetValue(path, out var known) && known.Stamp == stamp)
            return known.Words;

        if (await WordSource.OnDiskAsync(path, table, cancellationToken).ConfigureAwait(false) is not { } words)
            return null;

        entries[path] = new Entry(stamp, words);

        return words;
    }

    private sealed record Entry(FileStamp Stamp, FileWords Words);
}
