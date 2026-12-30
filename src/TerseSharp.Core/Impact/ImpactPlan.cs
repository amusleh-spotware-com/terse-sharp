using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal readonly record struct ProjectImpact(EditedProject Project, JudgedTrees? Trees)
{
    public bool Whole => Trees is null;
}

internal sealed record ImpactPlan(ProjectImpact[] Own, ProjectImpact[] Dependents, bool Narrowed, int Reached)
{
    public Task<bool> Regenerated { get; init; } = Task.FromResult(true);

    public ImpactPlan Awaiting(Task<bool> regenerated) => this with { Regenerated = AreBothAsync(Regenerated, regenerated) };

    private static async Task<bool> AreBothAsync(Task<bool> first, Task<bool> second) =>
        await first.ConfigureAwait(false) & await second.ConfigureAwait(false);

    public ProjectId[] Projects => [.. Own.Concat(Dependents).Select(static impact => impact.Project.Before.Id)];

    public int? Documents => Narrowed || (Dependents.Length == Reached - Own.Length && Array.TrueForAll(Dependents, static impact => impact.Whole))
        ? null
        : Dependents.Sum(static impact => impact.Trees?.After.Length ?? impact.Project.After.DocumentIds.Count);
}
