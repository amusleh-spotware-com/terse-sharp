using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal readonly record struct HeldBaselines(HashSet<ProjectId> Realized, HashSet<ProjectId> Cached, CompilationDiscard Discard)
{
    public static HeldBaselines Of(SolutionChange change, CompilationDiscard discard)
    {
        var held = new HeldBaselines([], [], discard);

        foreach (var id in change.Changed.Select(static document => document.ProjectId).Concat(EditGate.Dependents(change.Before, change.Changed)))
        {
            if (change.Before.GetProject(id)?.Realized() is not { } compilation)
                continue;

            held.Realized.Add(id);

            if (SuppressedDiagnostics.Diagnosed(compilation))
                held.Cached.Add(id);
        }

        return held;
    }

    public Realization Over(ProjectId[] projects) => new(projects.Count(Cached.Contains), projects.Count(Realized.Contains), projects.Length, Discard);
}
