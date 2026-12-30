using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core;

internal sealed class DocumentIndex
{
    private readonly ConcurrentDictionary<DocumentId, Entry> entries = new();
    private readonly ConcurrentDictionary<string, bool> generators = new(StringComparer.OrdinalIgnoreCase);

    public async ValueTask<bool> GeneratesAsync(Project project, DocumentId[] prompting, CancellationToken cancellationToken)
    {
        if (Awaits(project))
            return true;

        foreach (var document in prompting.Select(project.GetDocument).OfType<Document>())
        {
            if ((await FactsAsync(document, cancellationToken).ConfigureAwait(false)).Prompted)
                return true;
        }

        return false;
    }

    public void Keep(Solution solution)
    {
        foreach (var document in entries.Keys.Where(document => !solution.ContainsDocument(document)))
            entries.TryRemove(document, out _);
    }

    public async ValueTask<BaseLink[]> LinksAsync(IEnumerable<Document> naming, CancellationToken cancellationToken)
    {
        List<BaseLink> links = [];

        foreach (var document in naming)
            links.AddRange((await FactsAsync(document, cancellationToken).ConfigureAwait(false)).Links);

        return [.. links];
    }

    private bool Awaits(Project project) => project.AnalyzerReferences.Any(reference => !GeneratorPrompt.Awaited(project, reference) && Declares(reference));

    public async ValueTask<DocumentFacts> FactsAsync(Document document, CancellationToken cancellationToken)
    {
        var version = await document.GetTextVersionAsync(cancellationToken).ConfigureAwait(false);
        var options = document.Project.ParseOptions;

        if (entries.TryGetValue(document.Id, out var known) && known.Version == version && Equals(known.Options, options))
            return known.Facts;

        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var facts = root is null ? DocumentFacts.Unknown : DocumentFacts.From(root);

        return entries.AddOrUpdate(
            document.Id,
            static (_, read) => read,
            static (_, held, read) => held.Version == read.Version && Equals(held.Options, read.Options) ? held : read,
            new Entry(version, options, facts)).Facts;
    }

    private bool Declares(AnalyzerReference reference) => reference.FullPath is { Length: > 0 } path
        ? generators.GetOrAdd(path, static (_, loaded) => Declared(loaded), reference)
        : Declared(reference);

    private static bool Declared(AnalyzerReference reference) => !reference.GetGenerators(LanguageNames.CSharp).IsEmpty;

    private sealed record Entry(VersionStamp Version, ParseOptions? Options, DocumentFacts Facts);
}
