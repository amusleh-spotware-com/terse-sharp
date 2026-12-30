using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public sealed partial class LoadedWorkspace
{
    internal Action? BeforeAttempt { get; set; }

    private bool Applied(Solution rebased)
    {
        var held = workspace.CurrentSolution;
        var applied = false;

        try
        {
            applied = BuildHostRetry.Once(() => Attempted(rebased), () => IsUntouched(held, rebased));
        }
        finally
        {
            if (!applied)
                Interrupted();
        }

        return applied;
    }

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
