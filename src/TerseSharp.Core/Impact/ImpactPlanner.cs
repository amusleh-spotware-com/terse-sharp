using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal sealed class ImpactPlanner(SolutionChange change, bool guesses, CancellationToken cancellationToken)
{
    private readonly EditedProject[] own = [.. change.Changed.Select(static id => id.ProjectId).Distinct().Select(id => Edited(change, id)).OfType<EditedProject>()];
    private readonly EditedProject[] dependents = [.. EditGate.Dependents(change.Before, change.Changed).Select(id => Edited(change, id)).OfType<EditedProject>()];

    public static Task<ImpactPlan> PlanAsync(SolutionChange change, CancellationToken cancellationToken) =>
        new ImpactPlanner(change, guesses: false, cancellationToken).PlanAsync();

    public static Task<ImpactPlan> GuessedAsync(SolutionChange change, CancellationToken cancellationToken) =>
        new ImpactPlanner(change, guesses: true, cancellationToken).PlanAsync();

    private static EditedProject? Edited(SolutionChange change, ProjectId id) =>
        change.Before.GetProject(id) is { } before && change.After.GetProject(id) is { } after ? new EditedProject(before, after) : null;

    private async Task<ImpactPlan> PlanAsync()
    {
        if (Array.Exists(own, static project => project.Before.Language is not LanguageNames.CSharp))
            return new(Whole(own), Whole(dependents), Narrowed: false, own.Length + dependents.Length);

        return own is [var only]
            ? await PlanAsync(only).ConfigureAwait(false)
            : await ScopedAsync([.. await Task.WhenAll(own.Select(project => SurfaceDeltas.OfAsync(project, change.Changed, generated: true, cancellationToken))).ConfigureAwait(false)], kept: false).ConfigureAwait(false);
    }

    private async Task<ImpactPlan> PlanAsync(EditedProject only)
    {
        var generates = await GeneratedSources.MayChangeAsync(only, change.Changed, cancellationToken).ConfigureAwait(false);
        var kept = guesses || !generates;
        var regenerated = kept && generates ? Task.Run(() => GeneratedSources.AreSameAsync(only, cancellationToken), cancellationToken) : Task.FromResult(true);

        if (kept)
            await EditedCompilations.DeriveAsync(only, change.Changed, cancellationToken).ConfigureAwait(false);

        var plan = await ScopedAsync([await SurfaceDeltas.OfAsync(only, change.Changed, !kept, cancellationToken).ConfigureAwait(false)], kept).ConfigureAwait(false);

        return plan.Awaiting(regenerated);
    }

    private async Task<ImpactPlan> ScopedAsync(SurfaceDeltas[] deltas, bool kept)
    {
        var delta = new SurfaceDelta();

        foreach (var compared in deltas)
            delta.Merge(compared.Outside());

        await new Rebindings(own, [.. own.Concat(dependents).Where(static project => project.Before.Language is LanguageNames.CSharp).Select(static project => project.Before)], change.Changed, SurfaceReach.Friends).FollowAsync(delta, cancellationToken).ConfigureAwait(false);

        var judged = kept ? [await OwnPlan.OfAsync(own[0], change.Changed, deltas[0].Inside(), cancellationToken).ConfigureAwait(false)] : Whole(own);
        var wide = await IsWideAsync(delta).ConfigureAwait(false);

        if (delta.Unseen || (wide && await IsLiteralAsync().ConfigureAwait(false)))
            return new(judged, [], Narrowed: true, judged.Length);

        var passed = guesses && kept && await PassedReferences.ArePassedAsync(own[0], dependents, cancellationToken).ConfigureAwait(false);
        var reached = new DependentPlan(own, dependents, passed);

        return new(judged, wide ? Whole(dependents) : await reached.NamedAsync(delta, cancellationToken).ConfigureAwait(false), Narrowed: false, own.Length + dependents.Length)
        {
            Regenerated = Task.Run(() => reached.AreRegeneratedAsync(cancellationToken), cancellationToken),
        };
    }

    private static ProjectImpact[] Whole(EditedProject[] projects) => Array.ConvertAll(projects, static project => new ProjectImpact(project, Trees: null));

    private async Task<bool> IsWideAsync(SurfaceDelta delta)
    {
        if (delta.Everything || (delta.Imported && await HoldsErrorsAsync().ConfigureAwait(false)) || await SurfaceWidening.WidensAsync(delta, own, cancellationToken).ConfigureAwait(false))
            delta.Widen();

        return delta.Everything;
    }

    private async Task<bool> IsLiteralAsync() =>
        await LiteralEdits.AreInertAsync(own, change.Changed, cancellationToken).ConfigureAwait(false)
        && await LiteralEdits.AreUnobservedAsync(dependents, cancellationToken).ConfigureAwait(false);

    private async Task<bool> HoldsErrorsAsync()
    {
        foreach (var project in own)
        {
            if (await project.HoldsErrorsAsync(change.Changed, cancellationToken).ConfigureAwait(false))
                return true;
        }

        return false;
    }
}
