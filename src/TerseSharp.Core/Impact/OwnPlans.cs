using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal sealed class OwnPlans(EditedProject[] own, SurfaceDeltas[] deltas, IReadOnlyList<DocumentId> changed)
{
    private readonly HashSet<ProjectId> below = Below(own);

    public EditedProject[] Downstream => [.. own.Where(project => below.Contains(project.Before.Id))];

    public async Task<ProjectImpact[]> AloneAsync(CancellationToken cancellationToken) =>
        await Task.WhenAll(own.Select((project, index) => OwnPlan.OfAsync(project, changed, deltas[index].Inside(), cancellationToken))).ConfigureAwait(false);

    public static async Task<ProjectImpact[]> JoinedAsync(ProjectImpact[] alone, ProjectImpact[] reached, CancellationToken cancellationToken)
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

        return Array.Exists(others.After, tree => WholeOnly.NeedsOthers(compilation.GetSemanticModel(tree), cancellationToken))
            ? null
            : new([.. trees.Before.Union(others.Before)], [.. trees.After.Union(others.After)]);
    }

    private static HashSet<ProjectId> Below(EditedProject[] own)
    {
        var graph = own[0].Before.Solution.GetProjectDependencyGraph();

        return [.. own.SelectMany(project => graph.GetProjectsThatTransitivelyDependOnThisProject(project.Before.Id))];
    }
}
