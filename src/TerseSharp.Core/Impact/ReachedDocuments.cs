using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal sealed class ReachedDocuments(Project[] projects, ImpactWords index)
{
    private readonly HashSet<DocumentId> reached = [];
    private readonly HashSet<string> names = [with(StringComparer.Ordinal)];

    public static async Task<ILookup<ProjectId, DocumentId>> OfAsync(Project[] projects, SurfaceDelta delta, CancellationToken cancellationToken)
    {
        if (projects is [])
            return Array.Empty<DocumentId>().ToLookup(static id => id.ProjectId);

        var search = new ReachedDocuments(projects, ImpactWords.Of(projects[0].Solution));

        search.names.UnionWith(delta.Names);
        await search.DeriveAsync(delta.Types, cancellationToken).ConfigureAwait(false);
        await search.NameAsync(delta.Creations, cancellationToken).ConfigureAwait(false);

        return search.reached.ToLookup(static id => id.ProjectId);
    }

    private async Task DeriveAsync(HashSet<string> types, CancellationToken cancellationToken)
    {
        HashSet<string> seen = [with(StringComparer.Ordinal), .. types];
        var frontier = types;

        while (frontier.Count > 0)
        {
            HashSet<string> next = [with(StringComparer.Ordinal)];

            foreach (var link in await LinkedAsync(frontier, cancellationToken).ConfigureAwait(false))
            {
                if (link.Aliased)
                    names.Add(link.Name);

                if (seen.Add(link.Name))
                    next.Add(link.Name);
            }

            frontier = next;
        }
    }

    private async Task<List<NamedLink>> LinkedAsync(HashSet<string> frontier, CancellationToken cancellationToken)
    {
        var wanted = new WantedWords(TextWords.Hashed(frontier), Creations: false);
        List<NamedLink> found = [];

        foreach (var project in projects)
        {
            foreach (var id in await index.NamingAsync(project, wanted, cancellationToken).ConfigureAwait(false))
                found.AddRange(await LinkedAsync(project.GetDocument(id), frontier, cancellationToken).ConfigureAwait(false));
        }

        return found;
    }

    private async Task<NamedLink[]> LinkedAsync(Document? document, HashSet<string> frontier, CancellationToken cancellationToken)
    {
        if (document is null || await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
            return [];

        var links = BaseNames.Linking(root, frontier);

        if (Array.Exists(links, static link => !link.Aliased))
            reached.Add(document.Id);

        return links;
    }

    private async Task NameAsync(bool creations, CancellationToken cancellationToken)
    {
        var wanted = new WantedWords(TextWords.Hashed(names), creations);

        foreach (var project in projects)
            reached.UnionWith(await index.NamingAsync(project, wanted, cancellationToken).ConfigureAwait(false));
    }
}
