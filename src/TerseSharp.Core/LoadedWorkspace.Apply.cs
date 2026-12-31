using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public sealed partial class LoadedWorkspace
{
    internal Action? BeforeAttempt { get; set; }

    private bool Applied(Solution rebased, ReservedWrite? write = null)
    {
        var held = workspace.CurrentSolution;
        var applied = false;

        try
        {
            applied = write is { Own: { } own, Files: var files }
                ? AppliedDirectly(own, files)
                : BuildHostRetry.Once(() => Attempted(rebased), () => IsUntouched(held, rebased));
        }
        finally
        {
            if (!applied)
                Interrupted();
        }

        return applied;
    }

    private readonly record struct Landing(Solution Before, Solution Forked, Solution Rebased, ReservedWrite Write);

    private sealed record ReservedWrite(OwnChanges? Own, ReservedFiles Files) : IDisposable
    {
        public void Dispose() => Files.Dispose();
    }

    private static async Task<ReservedWrite?> ReservedAsync(OwnChanges? own, CancellationToken cancellationToken) =>
        await ReservedFiles.OfAsync(own?.Paths ?? [], cancellationToken).ConfigureAwait(false) is { } files ? new(own, files) : null;

    private bool AppliedDirectly(OwnChanges own, ReservedFiles files)
    {
        if (own.IsOvertakenIn(workspace.CurrentSolution))
            return false;

        own.LandIn(workspace, files);

        return true;
    }

    private static OwnChanges? OwnOf(Solution origin, Solution rebased, List<ProjectSnapshot> snapshots, int projects) =>
        snapshots.Count == projects && snapshots.TrueForAll(static snapshot => snapshot.Synced) ? OwnChanges.Between(origin, rebased) : null;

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
