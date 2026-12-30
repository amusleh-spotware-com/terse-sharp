using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal sealed record Rebindings(EditedProject[] Own, Project[] Searched, IReadOnlyList<DocumentId> Changed, SurfaceReach Reach)
{
    public async Task FollowAsync(SurfaceDelta delta, CancellationToken cancellationToken)
    {
        foreach (var space in await NewSpaces.NamedAsync(Own, delta.Spaces, cancellationToken).ConfigureAwait(false))
            delta.Rebind(space);

        if (delta.Imported)
            new SurfaceRebinding(delta, Reach).Break(await BrokenAsync(cancellationToken).ConfigureAwait(false));

        if (delta.Rebound.Count > 0 && !delta.Everything)
            new SurfaceRebinding(delta, Reach).Follow(await RootsAsync(new(TextWords.Hashed(delta.Rebound), Creations: false), cancellationToken).ConfigureAwait(false));
    }

    private async Task<List<SyntaxNode>> BrokenAsync(CancellationToken cancellationToken)
    {
        List<SyntaxNode> broken = [];

        foreach (var project in Own)
            broken.AddRange(await project.BrokenAsync(Changed, cancellationToken).ConfigureAwait(false));

        return broken;
    }

    private async Task<List<SyntaxNode>> RootsAsync(WantedWords wanted, CancellationToken cancellationToken)
    {
        List<SyntaxNode> roots = [];

        foreach (var project in Searched)
        {
            foreach (var id in await ImpactWords.Of(project.Solution).NamingAsync(project, wanted, cancellationToken).ConfigureAwait(false))
            {
                if (project.GetDocument(id) is { } document && await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } root)
                    roots.Add(root);
            }

            if (await GeneratedSources.GeneratesAsync(project, cancellationToken).ConfigureAwait(false))
                roots.AddRange((await GeneratedSources.NamingAsync(project, wanted, cancellationToken).ConfigureAwait(false)).Select(static tree => tree.GetRoot()));
        }

        return roots;
    }
}
