using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed class WordPlan
{
    private readonly SolutionWords? known;
    private readonly HashSet<ProjectId> kept = [];
    private readonly Dictionary<ProjectId, Dictionary<DocumentId, FileWords>> reused = [];

    public WordPlan(Solution solution, SolutionWords? known, HashSet<DocumentId> stale)
    {
        this.known = known;
        Projects = [.. solution.Projects];

        var moved = known?.Source is { } before ? Moved(solution, before, stale) : null;
        Listing = known?.Source is { } listed && IsSameListing(solution, listed) ? known.Documents : new();

        var touched = moved?.Select(static id => id.ProjectId).ToHashSet();

        foreach (var project in Projects)
        {
            if (known is not null && touched?.Contains(project.Id) is false && known.Projects.ContainsKey(project.Id))
                kept.Add(project.Id);
            else
                reused[project.Id] = Reused(project, (document, words) => moved is null ? !stale.Contains(document.Id) && Holds(document, words) : !moved.Contains(document.Id));
        }
    }

    public Project[] Projects { get; }

    public object Listing { get; }

    public List<Document> Unread { get; } = [];

    public ProjectWords Words(Project project, ConcurrentDictionary<DocumentId, FileWords> read)
    {
        if (known is not null && kept.Contains(project.Id))
            return known.Projects[project.Id];

        var held = reused[project.Id];
        DocumentId[] documents = [.. project.DocumentIds];

        return new ProjectWords(documents, Array.ConvertAll(documents, id => held.TryGetValue(id, out var words) ? words : read[id]));
    }

    private static HashSet<DocumentId> Moved(Solution solution, Solution before, HashSet<DocumentId> stale)
    {
        HashSet<DocumentId> moved = [.. stale];

        foreach (var change in solution.GetChanges(before).GetProjectChanges())
        {
            moved.UnionWith(change.GetChangedDocuments());
            moved.UnionWith(change.GetAddedDocuments());
            moved.UnionWith(change.GetRemovedDocuments());
        }

        return moved;
    }

    private static bool IsSameListing(Solution solution, Solution before)
    {
        var changes = solution.GetChanges(before);

        return !changes.GetAddedProjects().Any()
            && !changes.GetRemovedProjects().Any()
            && changes.GetProjectChanges().All(change => !change.GetAddedDocuments().Any()
                && !change.GetRemovedDocuments().Any()
                && change.GetChangedDocuments().All(id => string.Equals(solution.GetDocument(id)?.FilePath, before.GetDocument(id)?.FilePath, StringComparison.Ordinal)));
    }

    private Dictionary<DocumentId, FileWords> Reused(Project project, Func<Document, FileWords, bool> isCurrent)
    {
        var held = known?.Projects.TryGetValue(project.Id, out var words) is true ? words.ById() : [];
        Dictionary<DocumentId, FileWords> current = [with(held.Count)];

        foreach (var document in project.Documents)
        {
            if (held.TryGetValue(document.Id, out var file) && isCurrent(document, file))
                current[document.Id] = file;
            else
                Unread.Add(document);
        }

        return current;
    }

    private static bool Holds(Document document, FileWords words) =>
        !document.TryGetTextVersion(out var version) || version == words.Version;
}
