namespace TerseSharp.Server.Reports;

internal enum Signal
{
    Corrected,
    Doubted,
    Undone,
    Fallback,
    Refused,
}

internal readonly record struct Finding(Signal Signal, string Tool, string Error);

internal sealed record Sighting(Finding Finding, string Path, long Line, DateTimeOffset At);

internal sealed record SessionFacts(
    bool Active,
    IReadOnlyDictionary<string, int> Calls,
    IReadOnlyList<Sighting> Sightings,
    IReadOnlyCollection<string> Projects,
    int Unreadable);
