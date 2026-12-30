using System.Collections.Concurrent;
using System.Collections.Frozen;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed class SourceWordIndex : IDisposable
{
    private readonly WordTable table;
    private readonly ConcurrentDictionary<string, int> reread = new(PathBoundary.Comparer);
    private readonly SemaphoreSlim gate = new(1, 1);
    private SolutionWords? published;

    public SourceWordIndex()
    {
        table = new();
        Written = new(table);
        Loose = new(table);
    }

    public LooseWords Loose { get; }

    public WordTable Table => table;

    public WrittenNames Written { get; }

    public void Reread(string path) => reread.AddOrUpdate(path, 0, static (_, times) => times + 1);

    public async ValueTask<SolutionWords> OfAsync(Solution solution, CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref published) is { } known && known.Answers(solution) && reread.IsEmpty)
            return known;

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (published is { } current && current.Answers(solution) && reread.IsEmpty)
                return current;

            KeyValuePair<string, int>[] marked = [.. reread];
            var words = await BuiltAsync(solution, [.. marked.SelectMany(mark => solution.GetDocumentIdsWithFilePath(mark.Key))], cancellationToken).ConfigureAwait(false);

            Volatile.Write(ref published, words);

            foreach (var mark in marked)
                reread.TryRemove(mark);

            return words;
        }
        finally
        {
            gate.Release();
        }
    }

    public void Dispose() => gate.Dispose();

    private async Task<SolutionWords> BuiltAsync(Solution solution, HashSet<DocumentId> stale, CancellationToken cancellationToken)
    {
        var plan = new WordPlan(solution, published, stale);
        var read = new ConcurrentDictionary<DocumentId, FileWords>();

        await Parallel.ForEachAsync(
            plan.Unread,
            ParallelWork.Options(cancellationToken),
            async (document, token) => read[document.Id] = await WordSource.OfAsync(document, table, token).ConfigureAwait(false)).ConfigureAwait(false);

        return new SolutionWords(solution, table, plan.Projects.ToFrozenDictionary(static project => project.Id, project => plan.Words(project, read)))
        {
            Documents = plan.Listing,
        };
    }
}
