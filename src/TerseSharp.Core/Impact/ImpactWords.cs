using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal sealed class ImpactWords
{
    private static readonly ConditionalWeakTable<Workspace, ImpactWords> ByWorkspace = [];

    private readonly ConcurrentDictionary<ProjectId, ProjectWords> projects = [];
    private readonly ConditionalWeakTable<Project, ProjectWords> current = [];

    public static ImpactWords Of(Solution solution) => ByWorkspace.GetOrAdd(solution.Workspace, static _ => new ImpactWords());

    public async Task<DocumentId[]> NamingAsync(Project project, WantedWords wanted, CancellationToken cancellationToken)
    {
        var read = await ReadAsync(project, cancellationToken).ConfigureAwait(false);
        List<DocumentId> found = [];

        foreach (var document in read.Documents)
        {
            if (wanted.Wants(document.Words))
                found.Add(document.Id);
        }

        return [.. found];
    }

    public Task ReadAsync(IEnumerable<Project> named, CancellationToken cancellationToken) => Parallel.ForEachAsync(
        named,
        ParallelWork.Options(cancellationToken),
        async (project, token) => await ReadAsync(project, token).ConfigureAwait(false));

    public bool MayName(Project project, string name)
    {
        if (!current.TryGetValue(project, out var read))
            return true;

        uint[] wanted = [WordHash.Of(name)];

        return Array.Exists(read.Documents, document => document.Words.Names(wanted));
    }

    private async Task<ProjectWords> ReadAsync(Project project, CancellationToken cancellationToken)
    {
        if (current.TryGetValue(project, out var read))
            return read;

        read = await VersionedAsync(project, cancellationToken).ConfigureAwait(false);
        current.AddOrUpdate(project, read);

        return read;
    }

    private async Task<ProjectWords> VersionedAsync(Project project, CancellationToken cancellationToken)
    {
        var version = await project.GetLatestDocumentVersionAsync(cancellationToken).ConfigureAwait(false);
        var known = projects.GetValueOrDefault(project.Id);

        if (known is not null && known.Version == version && known.Holds(project.DocumentIds))
            return known;

        var held = known?.Documents.ToDictionary(static document => document.Id) ?? [];
        var documents = new DocumentWords[project.DocumentIds.Count];

        await Parallel.ForAsync(
            0,
            documents.Length,
            ParallelWork.Options(cancellationToken),
            async (index, token) => documents[index] = await ReadAsync(project, project.DocumentIds[index], held, token).ConfigureAwait(false)).ConfigureAwait(false);

        return projects[project.Id] = new(version, documents);
    }

    private static async Task<DocumentWords> ReadAsync(Project project, DocumentId id, Dictionary<DocumentId, DocumentWords> held, CancellationToken cancellationToken)
    {
        if (project.GetDocument(id) is not { } document)
            return new(id, VersionStamp.Default, new([], Creates: false));

        var version = await document.GetTextVersionAsync(cancellationToken).ConfigureAwait(false);

        return held.TryGetValue(id, out var known) && known.Version == version
            ? known
            : new(id, version, TextWords.From(await document.GetTextAsync(cancellationToken).ConfigureAwait(false)));
    }

    private readonly record struct DocumentWords(DocumentId Id, VersionStamp Version, TextWords Words);

    private sealed record ProjectWords(VersionStamp Version, DocumentWords[] Documents)
    {
        public bool Holds(IReadOnlyList<DocumentId> ids)
        {
            if (ids.Count != Documents.Length)
                return false;

            for (var index = 0; index < Documents.Length; index++)
            {
                if (ids[index] != Documents[index].Id)
                    return false;
            }

            return true;
        }
    }
}
