using System.Collections.Concurrent;
using System.Collections.Frozen;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct GeneratedWords(Document Document, FileWords Words);

internal sealed class SourceWordIndex : IDisposable
{
    private readonly WordTable table;
    private readonly ConcurrentDictionary<string, bool> reread = new(PathBoundary.Comparer);
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly ConcurrentDictionary<DocumentId, FileWords> generated = new();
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

    public void Reread(string path) => reread[path] = true;

    public async ValueTask<SolutionWords> OfAsync(Solution solution, CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref published) is { } known && known.Answers(solution) && reread.IsEmpty)
            return known;

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (published is { } current && current.Answers(solution) && reread.IsEmpty)
                return current;

            var words = await BuiltAsync(solution, Stale(solution), cancellationToken).ConfigureAwait(false);

            Volatile.Write(ref published, words);

            return words;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<GeneratedWords[]> GeneratedAsync(Project project, CancellationToken cancellationToken)
    {
        List<GeneratedWords> found = [];

        foreach (var document in await project.GetSourceGeneratedDocumentsAsync(cancellationToken).ConfigureAwait(false))
        {
            var version = await document.GetTextVersionAsync(cancellationToken).ConfigureAwait(false);

            if (!generated.TryGetValue(document.Id, out var words) || words.Version != version)
                words = generated[document.Id] = await WordSource.OfAsync(document, table, cancellationToken).ConfigureAwait(false);

            found.Add(new(document, words));
        }

        return [.. found];
    }

    public void Dispose() => gate.Dispose();

    private HashSet<DocumentId> Stale(Solution solution)
    {
        HashSet<DocumentId> stale = [];

        foreach (var path in reread.Keys)
        {
            if (reread.TryRemove(path, out _))
                stale.UnionWith(solution.GetDocumentIdsWithFilePath(path));
        }

        return stale;
    }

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
