using System.Diagnostics;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class ServerCensusTests
{
    private static readonly TimeSpan Day = TimeSpan.FromHours(24);

    private readonly MovedClock clock = new(new(Own().StartedUtc, TimeSpan.Zero));

    private int readings;

    [Fact]
    public void Lingering_WithinHalfTheAge_ReadsTheProcessesOnce_AndLaterAgain()
    {
        var census = Census([Own()]);

        census.Lingering();
        clock.Advance(Day / 4);
        census.Lingering();
        Assert.Equal(1, readings);

        clock.Advance(Day / 2);
        census.Lingering();
        Assert.Equal(2, readings);
    }

    [Fact]
    public void Lingering_ForARunningServer_NamesItOnceItIsOldEnough()
    {
        var own = Own();
        var census = Census([own]);

        clock.Advance(TimeSpan.FromHours(20));
        Assert.Empty(census.Lingering());

        clock.Advance(Day / 4);
        Assert.Equal([own], census.Lingering());
        Assert.Equal(1, readings);
    }

    [Fact]
    public void Lingering_ForAServerThatEndedOrWhoseIdAnotherProcessTook_NamesNothing()
    {
        var own = Own();
        var census = Census([own with { StartedUtc = own.StartedUtc.AddDays(-3) }, new(int.MaxValue - 1, own.StartedUtc.AddDays(-3))]);

        clock.Advance(Day * 2);

        Assert.Empty(census.Lingering());
    }

    private static ServerProcess Own()
    {
        using var process = Process.GetCurrentProcess();

        return new(process.Id, process.StartTime.ToUniversalTime());
    }

    private ServerCensus Census(ServerProcess[] servers) => new(
        clock,
        () =>
        {
            readings++;

            return servers;
        },
        Day);
}
