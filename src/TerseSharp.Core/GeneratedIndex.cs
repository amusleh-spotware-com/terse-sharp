using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct GeneratedWords(Document Document, FileWords Words);

internal sealed class GeneratedIndex
{
    private readonly ConditionalWeakTable<Project, GeneratedWords[]> read = [];
    private readonly ConcurrentDictionary<ProjectId, GeneratedFile[]> known = new();
    private object? listed;

    public SourceWordIndex Words { get; } = new();

    public DocumentIndex Facts { get; } = new();

    public async Task<NamedDocuments> ReadAsync(Solution solution, IEnumerable<Project> projects, CancellationToken cancellationToken)
    {
        var words = await Words.OfAsync(solution, cancellationToken).ConfigureAwait(false);
        Project[] asked = [.. projects];
        var found = new GeneratedWords[asked.Length][];

        Prune(solution, words.Documents);

        await Parallel.ForEachAsync(
            Enumerable.Range(0, asked.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) => found[index] = await OfAsync(asked[index], words, token).ConfigureAwait(false)).ConfigureAwait(false);

        return new(words, asked.Zip(found).ToFrozenDictionary(static pair => pair.First.Id, static pair => pair.Second));
    }

    public async Task<int> UnreadAsync(NamedDocuments documents, IEnumerable<Project> projects, CancellationToken cancellationToken)
    {
        var unread = 0;

        foreach (var project in projects.Where(project => !documents.IsRead(project)))
            unread += await GeneratesAsync(project, documents.Words, cancellationToken).ConfigureAwait(false) ? 1 : 0;

        return unread;
    }

    private ValueTask<bool> GeneratesAsync(Project project, SolutionWords words, CancellationToken cancellationToken) =>
        project.Language is LanguageNames.CSharp
            ? Facts.GeneratesAsync(project, words.Holding(project.Id, words.Table.Named(GeneratorPrompt.Words)), cancellationToken)
            : new(false);

    private async Task<GeneratedWords[]> OfAsync(Project project, SolutionWords words, CancellationToken cancellationToken)
    {
        if (read.TryGetValue(project, out var held))
            return held;

        var found = await GeneratesAsync(project, words, cancellationToken).ConfigureAwait(false)
            ? await ScannedAsync(project, cancellationToken).ConfigureAwait(false)
            : [];

        read.TryAdd(project, found);

        return found;
    }

    private async Task<GeneratedWords[]> ScannedAsync(Project project, CancellationToken cancellationToken)
    {
        var before = known.GetValueOrDefault(project.Id) ?? [];
        List<GeneratedWords> found = [];

        foreach (var document in await project.GetSourceGeneratedDocumentsAsync(cancellationToken).ConfigureAwait(false))
        {
            var version = await document.GetTextVersionAsync(cancellationToken).ConfigureAwait(false);
            var words = Array.Find(before, file => file.Id == document.Id && file.Words?.Version == version).Words
                ?? await WordSource.OfAsync(document, Words.Table, cancellationToken).ConfigureAwait(false);

            found.Add(new(document, words));
        }

        known[project.Id] = [.. found.Select(static entry => new GeneratedFile(entry.Document.Id, entry.Words))];

        return [.. found];
    }

    private void Prune(Solution solution, object listing)
    {
        if (ReferenceEquals(Interlocked.Exchange(ref listed, listing), listing))
            return;

        Words.Written.Keep(solution);
        Facts.Keep(solution);

        foreach (var project in known.Keys.Where(project => !solution.ContainsProject(project)))
            known.TryRemove(project, out _);
    }

    private readonly record struct GeneratedFile(DocumentId Id, FileWords? Words);
}
