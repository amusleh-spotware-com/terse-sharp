using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal sealed record Rebindings(EditedProject[] Own, EditedProject[] Searched, IReadOnlyList<DocumentId> Changed, SurfaceReach Reach)
{
    public async Task FollowAsync(SurfaceDelta delta, CancellationToken cancellationToken)
    {
        foreach (var space in await NewSpaces.NamedAsync(Own, delta.Spaces, cancellationToken).ConfigureAwait(false))
            delta.Rebind(space);

        if (delta.Imported)
            new SurfaceRebinding(delta, Reach).Bind(await MovedAsync(cancellationToken).ConfigureAwait(false));

        if (delta.Rebound.Count > 0 && !delta.Everything)
            new SurfaceRebinding(delta, Reach).Follow(await SearchedFile.RootsAsync(Searched, new(TextWords.Hashed(delta.Rebound), Creations: false), cancellationToken).ConfigureAwait(false));
    }

    private async Task<List<SyntaxNode>> MovedAsync(CancellationToken cancellationToken)
    {
        List<SyntaxNode> moved = [];

        foreach (var project in Own)
            moved.AddRange(await SurfaceMeaning.MovedAsync(project, Changed, cancellationToken).ConfigureAwait(false));

        return moved;
    }
}
