using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public sealed class SettledMemo<TAnswer>
    where TAnswer : class
{
    private readonly ConditionalWeakTable<Solution, Held> known = [];

    public TAnswer? Find(LoadedWorkspace workspace) =>
        IsWatched(workspace.Sync) && known.TryGetValue(workspace.Solution, out var held) && held.Events == workspace.Sync.Events ? held.Answer : null;

    public Moment Before(LoadedWorkspace workspace) => new(workspace.Solution, workspace.Sync.Events);

    public TAnswer Keep(Moment moment, TAnswer answer)
    {
        known.AddOrUpdate(moment.Solution, new(answer, moment.Events));

        return answer;
    }

    private static bool IsWatched(WorkspaceSync sync) => sync is { State: WatchState.Active, Reloading: false };

    public readonly record struct Moment(Solution Solution, int Events);

    private sealed record Held(TAnswer Answer, int Events);
}
