using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class HeapReadingTests
{
    private const long Megabyte = 1024 * 1024;

    [Fact]
    public void Describe_AfterAFullCompactingCollection_SeparatesWhatSurvivedFromWhatIsAllocatedAndCountsTheSweep() =>
        Assert.Equal(
            "managed heap allocated=7147MB survivedLastGc=1653MB fragmented=300MB committed=7600MB lastGc=gen2#41 (full, compacted) reclaims=3 deferred=2",
            new HeapReading(7147 * Megabyte, 1653 * Megabyte, 300 * Megabyte, 7600 * Megabyte, new(2, 41, true)).Describe(3, 2));

    [Fact]
    public void Describe_AfterAnEphemeralCollection_SaysGen2GarbageStillCountsAsSurvived() =>
        Assert.Contains(
            "lastGc=gen0#900 (ephemeral - gen2 garbage still counts as survived) reclaims=0 deferred=5",
            new HeapReading(900 * Megabyte, 800 * Megabyte, 10 * Megabyte, 1000 * Megabyte, new(0, 900, true)).Describe(0, 5),
            StringComparison.Ordinal);

    [Fact]
    public void Describe_AfterABackgroundFullCollection_DoesNotClaimItCompacted() =>
        Assert.Contains(
            "lastGc=gen2#7 (full) reclaims",
            new HeapReading(10 * Megabyte, 5 * Megabyte, 1 * Megabyte, 20 * Megabyte, new(2, 7, false)).Describe(0, 0),
            StringComparison.Ordinal);

    [Fact]
    public void Describe_BeforeAnyCollection_ClaimsNothingLive()
    {
        var described = new HeapReading(12 * Megabyte, 0, 0, 0, new(0, 0, false)).Describe(0, 0);

        Assert.Equal("managed heap allocated=12MB, no collection has run so nothing is known live, reclaims=0 deferred=0", described);
        Assert.DoesNotContain("survivedLastGc", described, StringComparison.Ordinal);
    }

    [Fact]
    public void Now_AfterACollection_ReadsThisProcessesLastCollection()
    {
        GC.Collect(2, GCCollectionMode.Forced, blocking: true);

        var reading = HeapReading.Now();

        Assert.True(reading.Last.Index > 0);
        Assert.True(reading.Survived > 0);
        Assert.True(reading.Allocated > 0);
    }
}
