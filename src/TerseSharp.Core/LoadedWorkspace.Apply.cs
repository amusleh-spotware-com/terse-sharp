using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public sealed partial class LoadedWorkspace
{
    internal Action? BeforeAttempt { get; set; }

    private bool Applied(Solution rebased, Solution? origin = null)
    {
        var held = workspace.CurrentSolution;
        var applied = false;

        try
        {
            applied = origin is not null && OwnAdditions.Between(origin, rebased) is { Added: not [] } additions
                ? AppliedDirectly(additions)
                : BuildHostRetry.Once(() => Attempted(rebased), () => IsUntouched(held, rebased));
        }
        finally
        {
            if (!applied)
                Interrupted();
        }

        return applied;
    }

    private readonly record struct Landing(Solution Before, Solution Forked, Solution Rebased, bool Globbed)
    {
        public Solution? Origin => Globbed ? Before : null;
    }

    private bool AppliedDirectly(OwnAdditions additions)
    {
        if (additions.IsOvertakenIn(workspace.CurrentSolution))
            return false;

        var landed = additions.LandedIn(workspace);

        return additions.Changed is [] || workspace.TryApplyChanges(landed);
    }

    private static bool AreGlobbed(List<ProjectSnapshot> snapshots, Dictionary<ProjectId, List<string>> added) =>
        added.Count > 0 && snapshots.Count == added.Count && snapshots.TrueForAll(static snapshot => snapshot.Synced);

    private bool Attempted(Solution rebased)
    {
        BeforeAttempt?.Invoke();

        lock (ProjectGlobs.EvaluationGate)
            return workspace.TryApplyChanges(rebased);
    }

    private bool IsUntouched(Solution held, Solution rebased) =>
        ReferenceEquals(workspace.CurrentSolution, held)
        && Paths(held, rebased, static change => change.GetAddedDocuments()).All(static path => FileStamp.Of(path) == FileStamp.Missing);
}
