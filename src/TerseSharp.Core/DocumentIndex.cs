using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core;

internal sealed class DocumentIndex : IDisposable
{
    private readonly ConcurrentDictionary<DocumentId, Entry> entries = new();
    private readonly ConcurrentDictionary<string, bool> generators = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim gate = new(1, 1);

    public async Task<ILookup<ProjectId, DocumentFacts>> FactsAsync(Project[] projects, CancellationToken cancellationToken)
    {
        Document[] documents = [.. projects.SelectMany(static project => project.Documents)];
        var facts = new DocumentFacts[documents.Length];

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await Parallel.ForEachAsync(
                Enumerable.Range(0, documents.Length),
                ParallelWork.Options(cancellationToken),
                async (index, token) => facts[index] = await FactsAsync(documents[index], token).ConfigureAwait(false)).ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }

        return documents.Zip(facts).ToLookup(static pair => pair.First.Project.Id, static pair => pair.Second);
    }

    public bool Generates(Project project, IEnumerable<DocumentFacts> facts) =>
        facts.Any(static document => document.Prompted)
        || project.AnalyzerReferences.Any(reference => !GeneratorPrompt.Awaited(project, reference) && Declares(reference));

    public void Dispose() => gate.Dispose();

    private async ValueTask<DocumentFacts> FactsAsync(Document document, CancellationToken cancellationToken)
    {
        var version = await document.GetTextVersionAsync(cancellationToken).ConfigureAwait(false);
        var options = document.Project.ParseOptions;

        if (entries.TryGetValue(document.Id, out var known) && known.Version == version && Equals(known.Options, options))
            return known.Facts;

        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var facts = root is null ? DocumentFacts.Unknown : DocumentFacts.From(root);

        entries[document.Id] = new Entry(version, options, facts);

        return facts;
    }

    private bool Declares(AnalyzerReference reference) => reference.FullPath is { Length: > 0 } path
        ? generators.GetOrAdd(path, static (_, loaded) => Declared(loaded), reference)
        : Declared(reference);

    private static bool Declared(AnalyzerReference reference) => !reference.GetGenerators(LanguageNames.CSharp).IsEmpty;

    private sealed record Entry(VersionStamp Version, ParseOptions? Options, DocumentFacts Facts);
}
