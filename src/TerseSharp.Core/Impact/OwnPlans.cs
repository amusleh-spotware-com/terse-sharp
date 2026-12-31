using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal sealed class OwnPlans(EditedProject[] own, SurfaceDeltas[] deltas, IReadOnlyList<DocumentId> changed)
{
    private readonly HashSet<ProjectId> below = Below(own);

    public EditedProject[] Downstream => [.. own.Where(project => below.Contains(project.Before.Id))];

    public async Task<ProjectImpact[]> AloneAsync(CancellationToken cancellationToken) =>
        await Task.WhenAll(own.Select((project, index) => OwnPlan.OfAsync(project, changed, deltas[index].Inside(), cancellationToken))).ConfigureAwait(false);

    public async Task<ProjectImpact[]> JoinedAsync(ProjectImpact[] alone, ProjectImpact[] further, ReachedFiles reached, CancellationToken cancellationToken) =>
        await Task.WhenAll((await JoinedAsync(alone, further, cancellationToken).ConfigureAwait(false)).Select(impact => ReachedAsync(impact, reached, cancellationToken))).ConfigureAwait(false);

    private async Task<ProjectImpact> ReachedAsync(ProjectImpact impact, ReachedFiles reached, CancellationToken cancellationToken)
    {
        var project = impact.Project.After;

        if (impact.Trees is null || !below.Contains(project.Id) || await project.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
            return impact;

        var edited = await EditedProject.TreesAsync(project, [.. reached.Documents(project.Id).Intersect(changed)], cancellationToken).ConfigureAwait(false);

        return Array.Exists(edited, tree => WholeOnly.NeedsOthers(compilation.ModelOf(tree), cancellationToken)) ? impact with { Trees = null } : impact;
    }

    private static async Task<ProjectImpact[]> JoinedAsync(ProjectImpact[] alone, ProjectImpact[] reached, CancellationToken cancellationToken)
    {
        var impacts = reached.ToDictionary(static impact => impact.Project.Before.Id);
        List<ProjectImpact> joined = [with(alone.Length)];

        foreach (var impact in alone)
        {
            joined.Add(impacts.TryGetValue(impact.Project.Before.Id, out var further)
                ? impact with { Trees = await JoinedAsync(impact, further, cancellationToken).ConfigureAwait(false) }
                : impact);
        }

        return [.. joined];
    }

    private static async Task<JudgedTrees?> JoinedAsync(ProjectImpact alone, ProjectImpact further, CancellationToken cancellationToken)
    {
        if (alone.Trees is not { } trees || further.Trees is not { } others || await alone.Project.After.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
            return null;

        return Array.Exists(others.After, tree => WholeOnly.NeedsOthers(compilation.ModelOf(tree), cancellationToken))
            ? null
            : new([.. trees.Before.Union(others.Before)], [.. trees.After.Union(others.After)]);
    }

    private static HashSet<ProjectId> Below(EditedProject[] own)
    {
        var graph = own[0].Before.Solution.GetProjectDependencyGraph();

        return [.. own.SelectMany(project => graph.GetProjectsThatTransitivelyDependOnThisProject(project.Before.Id))];
    }
}
