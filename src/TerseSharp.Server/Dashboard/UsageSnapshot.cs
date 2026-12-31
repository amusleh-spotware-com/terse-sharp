using System.Collections.Immutable;

namespace TerseSharp.Server.Dashboard;

internal readonly record struct LineSpan(string Path, long Offset, int Length);

internal sealed record IndexedCall(long Id, CallEvent Call, LineSpan Line)
{
    public bool Unattributed { get; init; }
}

internal sealed record UsageSnapshot(long Version, ImmutableArray<IndexedCall> Calls, ImmutableArray<BlockEvent> Blocks)
{
    public static UsageSnapshot Empty { get; } = new(0, [], []);

    public int Unreadable { get; init; }

    public DateTimeOffset? First => (Calls, Blocks) switch
    {
        ([], []) => null,
        ([var call, ..], []) => call.Call.At,
        ([], [var block, ..]) => block.At,
        ([var call, ..], [var block, ..]) => call.Call.At < block.At ? call.Call.At : block.At,
    };

    public int After(DateTimeOffset now) =>
        Calls.Count(entry => entry.Call.At > now) + Blocks.Count(block => block.At > now);
}
