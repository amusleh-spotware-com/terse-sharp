using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal sealed class ReachedDocuments(EditedProject[] projects, CancellationToken cancellationToken)
{
    private readonly HashSet<SearchedFile> reached = [];
    private readonly HashSet<string> names = [with(StringComparer.Ordinal)];
    private readonly HashSet<string> parts = [with(StringComparer.Ordinal)];

    public static async Task<ReachedFiles> OfAsync(EditedProject[] projects, SurfaceDelta delta, CancellationToken cancellationToken)
    {
        var search = new ReachedDocuments(projects, cancellationToken);

        search.names.UnionWith(delta.Names);
        await search.DeriveAsync(delta.Types).ConfigureAwait(false);
        await search.JoinAsync().ConfigureAwait(false);
        await search.NameAsync(delta.Creations).ConfigureAwait(false);

        return new(search.reached);
    }

    private async Task DeriveAsync(HashSet<string> types)
    {
        HashSet<string> seen = [with(StringComparer.Ordinal), .. types];
        var frontier = types;

        while (frontier.Count > 0)
        {
            HashSet<string> next = [with(StringComparer.Ordinal)];

            foreach (var file in await NamingAsync(frontier).ConfigureAwait(false))
            {
                foreach (var link in await LinkedAsync(file, frontier).ConfigureAwait(false))
                {
                    if (seen.Add(link.Name))
                        next.Add(link.Name);
                }
            }

            frontier = next;
        }
    }

    private async Task<NamedLink[]> LinkedAsync(SearchedFile file, HashSet<string> frontier)
    {
        if (await file.RootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
            return [];

        var links = BaseNames.Linking(root, frontier);

        foreach (var link in links)
            Note(link, file);

        return links;
    }

    private void Note(NamedLink link, SearchedFile file)
    {
        if (link.Aliased)
            names.Add(link.Name);
        else
            reached.Add(file);

        if (link.Partial)
            parts.Add(link.Name);
    }

    private async Task JoinAsync()
    {
        if (parts.Count is 0)
            return;

        foreach (var file in await NamingAsync(parts).ConfigureAwait(false))
        {
            if (await file.RootAsync(cancellationToken).ConfigureAwait(false) is { } root && BaseNames.IsDeclaring(root, parts))
                reached.Add(file);
        }
    }

    private async Task NameAsync(bool creations)
    {
        foreach (var project in projects)
            reached.UnionWith(await SearchedFile.NamingAsync(project, new(TextWords.Hashed(names), creations), cancellationToken).ConfigureAwait(false));
    }

    private async Task<List<SearchedFile>> NamingAsync(HashSet<string> wanted)
    {
        List<SearchedFile> found = [];

        foreach (var project in projects)
            found.AddRange(await SearchedFile.NamingAsync(project, new(TextWords.Hashed(wanted), Creations: false), cancellationToken).ConfigureAwait(false));

        return found;
    }
}
