using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed record RegisteredNames(string[] Names, int Unreadable)
{
    public static readonly RegisteredNames None = new([], 0);
}

internal sealed class RazorRegistrationFacts
{
    private readonly ConcurrentDictionary<DocumentId, Entry> entries = new();
    private readonly ConditionalWeakTable<Solution, RegisteredNames> solutions = [];

    public async ValueTask<RegisteredNames> OfAsync(LoadedWorkspace workspace, CancellationToken cancellationToken)
    {
        var solution = workspace.Solution;

        if (solutions.TryGetValue(solution, out var known))
            return known;

        var words = await workspace.Indexes.Words.OfAsync(solution, cancellationToken).ConfigureAwait(false);
        var adding = words.Table.Containing(["Add"]);
        Document[] documents = [.. solution.Projects.SelectMany(project => project.Language is LanguageNames.CSharp ? words.Holding(project.Id, adding).Select(project.GetDocument).OfType<Document>() : project.Documents)];
        var read = await EachAsync(documents.Where(document => IsAuthored(workspace.Root, document)), cancellationToken).ConfigureAwait(false);

        foreach (var gone in entries.Keys.Where(id => !solution.ContainsDocument(id)))
            entries.TryRemove(gone, out _);

        return solutions.GetValue(solution, _ => new([.. read.SelectMany(static file => file.Names).Distinct(StringComparer.Ordinal)], read.Sum(static file => file.Unreadable)));
    }

    private static bool IsAuthored(string root, Document document) =>
        document.FilePath is { Length: > 0 } path && !GeneratedCode.IsGenerated(root, path);

    private async Task<RegisteredNames[]> EachAsync(IEnumerable<Document> documents, CancellationToken cancellationToken)
    {
        Document[] asked = [.. documents];
        var read = new RegisteredNames[asked.Length];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, asked.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) => read[index] = await OfAsync(asked[index], token).ConfigureAwait(false)).ConfigureAwait(false);

        return read;
    }

    private async ValueTask<RegisteredNames> OfAsync(Document document, CancellationToken cancellationToken)
    {
        var version = await document.GetTextVersionAsync(cancellationToken).ConfigureAwait(false);
        var options = document.Project.ParseOptions;

        if (entries.TryGetValue(document.Id, out var known) && known.Version == version && Equals(known.Options, options))
            return known.Names;

        var names = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } root ? RazorRegistrations.In(root) : RegisteredNames.None;

        entries[document.Id] = new(version, options, names);

        return names;
    }

    private sealed record Entry(VersionStamp Version, ParseOptions? Options, RegisteredNames Names);
}
