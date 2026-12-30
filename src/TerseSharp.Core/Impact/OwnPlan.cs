using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal static class OwnPlan
{
    private const int WholeShare = 4;

    public static async Task<ProjectImpact> OfAsync(EditedProject project, IReadOnlyList<DocumentId> changed, SurfaceDelta delta, CancellationToken cancellationToken)
    {
        await new Rebindings([project], [project.Before], changed, SurfaceReach.Itself).FollowAsync(delta, cancellationToken).ConfigureAwait(false);

        return new(project, delta.Everything || await IsWideAsync(project, changed, delta, cancellationToken).ConfigureAwait(false) ? null : await JudgedAsync(project, changed, delta, cancellationToken).ConfigureAwait(false));
    }

    private static async Task<bool> IsWideAsync(EditedProject project, IReadOnlyList<DocumentId> changed, SurfaceDelta delta, CancellationToken cancellationToken) =>
        await Interceptions.AreHeldAsync(project.Before, cancellationToken).ConfigureAwait(false)
        || (delta.Imported && await project.HoldsErrorsAsync(changed, cancellationToken).ConfigureAwait(false))
        || await SurfaceWidening.WidensAsync(delta, [project], cancellationToken).ConfigureAwait(false);

    private static async Task<JudgedTrees?> JudgedAsync(EditedProject project, IReadOnlyList<DocumentId> changed, SurfaceDelta delta, CancellationToken cancellationToken)
    {
        if (await project.After.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } after || await project.Before.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } before)
            return null;

        var reported = await SuppressedDiagnostics.CompilerAsync(project.Before, before, cancellationToken).ConfigureAwait(false);
        var edited = new JudgedTrees(await EditedProject.TreesAsync(project.Before, changed, cancellationToken).ConfigureAwait(false), await EditedProject.TreesAsync(project.After, changed, cancellationToken).ConfigureAwait(false));

        if (ConfinedChange.Judged(new(before, after, reported), delta, edited, cancellationToken) is not { } judged || await ReachedAsync(project, changed, delta, cancellationToken).ConfigureAwait(false) is not { } reached)
            return null;

        SyntaxTree[] others = [.. reached.Except(judged.Before).Except(judged.After)];

        return new([.. judged.Before, .. others], [.. judged.After, .. others]);
    }

    private static async Task<SyntaxTree[]?> ReachedAsync(EditedProject project, IReadOnlyList<DocumentId> changed, SurfaceDelta delta, CancellationToken cancellationToken)
    {
        if (!delta.Declared)
            return [];

        var reached = await ReachedDocuments.OfAsync([project.After], delta, cancellationToken).ConfigureAwait(false);
        DocumentId[] documents = [.. reached[project.After.Id].Except(changed)];

        if (documents.Length * WholeShare > project.After.DocumentIds.Count)
            return null;

        return
        [
            .. await EditedProject.TreesAsync(project.After, documents, cancellationToken).ConfigureAwait(false),
            .. await GeneratedSources.NamingAsync(project.Before, new(TextWords.Hashed(delta.Names), delta.Creations), cancellationToken).ConfigureAwait(false),
        ];
    }
}
