namespace TerseSharp.Server;

internal static class PhaseMemo
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private static readonly SettledMemo<Reading> Measured = new();

    public static async Task<PhaseLatency> OfAsync(LoadedWorkspace workspace, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (Measured.Find(workspace) is { } known && clock.GetElapsedTime(known.TakenAt) < Window)
            return known.Latency;

        var moment = Measured.Before(workspace);
        var latency = await PhaseProbe.MeasureAsync(workspace, cancellationToken).ConfigureAwait(false);

        return Measured.Keep(moment, new(latency, clock.GetTimestamp())).Latency;
    }

    private sealed record Reading(PhaseLatency Latency, long TakenAt);
}
