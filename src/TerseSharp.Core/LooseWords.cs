using System.Collections.Concurrent;

namespace TerseSharp.Core;

internal sealed class LooseWords(WordTable table)
{
    private readonly ConcurrentDictionary<string, LooseFile> read = new(PathBoundary.Comparer);
    private readonly LooseHolds holds = new();

    public int Held => holds.Count;

    public async Task<string[]> NamingAsync(string[] paths, Func<WordTable, WordSet?> wanted, CancellationToken cancellationToken)
    {
        var since = paths is [var first, ..] ? holds.Follow(first) : 0;
        var words = Array.ConvertAll(paths, holds.WordsOf);

        await Parallel.ForEachAsync(
            Enumerable.Range(0, paths.Length).Where(index => words[index] is null),
            ParallelWork.Options(cancellationToken),
            async (index, token) => words[index] = await OfAsync(paths[index], since, token).ConfigureAwait(false)).ConfigureAwait(false);

        return wanted(table) is { } names
            ? [.. paths.Where((_, index) => words[index] is not { } held || held.MayHold(names))]
            : paths;
    }

    private async ValueTask<FileWords?> OfAsync(string path, long since, CancellationToken cancellationToken)
    {
        var proof = FileProof.Of(path);

        if (proof.IsProven && read.TryGetValue(path, out var known) && known.Proof == proof)
        {
            holds.Hold(known, since);

            return known.Words;
        }

        if (await WordSource.OnDiskAsync(path, table, cancellationToken).ConfigureAwait(false) is not { } words)
            return null;

        var file = read[path] = new LooseFile(path, proof, words);

        holds.Hold(file, since);

        return words;
    }
}
