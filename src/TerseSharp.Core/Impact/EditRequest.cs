using System.Diagnostics;

namespace TerseSharp.Core.Impact;

internal readonly record struct EditRequest(LoadedWorkspace Workspace, SolutionChange Change, EditOptions Options, HeldBaselines Held)
{
    public async Task<PolicyVerdict> PolicyAsync(CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var policy = await PolicyGate.EvaluateAsync(Workspace, Change.After, Change.Changed, Options, cancellationToken).ConfigureAwait(false);

        return policy with { Took = Stopwatch.GetElapsedTime(started) };
    }
}

internal readonly record struct GatePlan(ImpactPlan Impact, TimeSpan Took)
{
    public static async Task<GatePlan> TimedAsync(Func<SolutionChange, CancellationToken, Task<ImpactPlan>> plan, SolutionChange change, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();

        return new(await plan(change, cancellationToken).ConfigureAwait(false), Stopwatch.GetElapsedTime(started));
    }
}
