using TerseSharp.Dashboard.Contracts;

namespace TerseSharp.Server.Dashboard;

internal static class TimeFigures
{
    public static TimeReport Report(UsageSnapshot current, int secondsPerTurn) => new(
        Sum(current.Calls, secondsPerTurn),
        [
            .. current.Calls
                .GroupBy(static entry => entry.Call.Tool, StringComparer.Ordinal)
                .Select(group => new ToolTime(group.Key, Sum(group, secondsPerTurn)))
                .Where(static row => row.Saved is not { Runs: 0, RoundTrips: 0 })
                .OrderByDescending(static row => row.Saved.Milliseconds)
                .ThenBy(static row => row.Tool, StringComparer.Ordinal),
        ]);

    public static TimeSaved One(CallEvent call, int secondsPerTurn) => new(
        call.RepeatedRunMilliseconds is null ? 0 : 1,
        call.RepeatedRunMilliseconds - call.Milliseconds ?? 0,
        call.RoundTrips,
        secondsPerTurn);

    public static long? Saved(CallEvent call, int secondsPerTurn) =>
        One(call, secondsPerTurn) is var saved and not { Runs: 0, TurnMilliseconds: 0 } ? saved.Milliseconds : null;

    private static TimeSaved Sum(IEnumerable<IndexedCall> calls, int secondsPerTurn) => calls
        .Select(entry => One(entry.Call, secondsPerTurn))
        .Aggregate(new TimeSaved(0, 0, 0, secondsPerTurn), static (sum, one) => sum with
        {
            Runs = sum.Runs + one.Runs,
            RunMilliseconds = sum.RunMilliseconds + one.RunMilliseconds,
            RoundTrips = sum.RoundTrips + one.RoundTrips,
        });
}
