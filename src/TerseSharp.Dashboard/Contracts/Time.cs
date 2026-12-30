using System.Collections.Immutable;

namespace TerseSharp.Dashboard.Contracts;

public sealed record TimeSaved(int Runs, long RunMilliseconds, int RoundTrips, int SecondsPerTurn)
{
    public long TurnMilliseconds => 1_000L * RoundTrips * SecondsPerTurn;

    public long Milliseconds => RunMilliseconds + TurnMilliseconds;
}

public sealed record ToolTime(string Tool, TimeSaved Saved);

public sealed record TimeReport(TimeSaved Total, ImmutableArray<ToolTime> Tools);
