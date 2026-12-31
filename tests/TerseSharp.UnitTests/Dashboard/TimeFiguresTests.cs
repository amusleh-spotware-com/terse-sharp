using System.Diagnostics;
using TerseSharp.Core;
using TerseSharp.Dashboard.Charts;
using TerseSharp.Dashboard.Contracts;
using TerseSharp.Server;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.UnitTests.Dashboard;

public sealed class TimeFiguresTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 10, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Report_AddsRunsNotRepeatedAndRoundTripsNotMade_AndRanksTheToolsByTime()
    {
        var report = TimeFigures.Report(Snapshot(
            Call("build", 1_000) with { RepeatedRunMilliseconds = 61_000 },
            Call("read_text", 5_000) with { RoundTrips = 3 },
            Call("run_tests", 2_000) with { RepeatedRunMilliseconds = 32_000, RoundTrips = 1 },
            Call("search_text", 9_000)), secondsPerTurn: 6);

        Assert.Equal(new TimeSaved(2, 90_000, 4, 6), report.Total);
        Assert.Equal(114_000, report.Total.Milliseconds);
        Assert.Equal(["build", "run_tests", "read_text"], report.Tools.Select(static row => row.Tool));
        Assert.Equal([60_000, 36_000, 18_000], report.Tools.Select(static row => row.Saved.Milliseconds));
    }

    [Fact]
    public void Report_ForAReplayThatTookLongerThanItsRun_KeepsTheLoss()
    {
        var report = TimeFigures.Report(Snapshot(Call("analyze", 5_000) with { RepeatedRunMilliseconds = 2_000 }), secondsPerTurn: 6);

        Assert.Equal(-3_000, report.Total.Milliseconds);
        Assert.Equal(-3_000, Assert.Single(report.Tools).Saved.Milliseconds);
    }

    [Theory]
    [InlineData(0, 0L, null)]
    [InlineData(6, 12_000L, 12_000L)]
    [InlineData(60, 120_000L, 120_000L)]
    public void SecondsPerTurn_IsAFactorOfStoredRoundTrips_AndZeroLeavesThemOut(int seconds, long total, long? call)
    {
        var stored = Call("read_text", 1) with { RoundTrips = 2 };
        var report = TimeFigures.Report(Snapshot(stored), seconds);

        Assert.Equal((total, 2), (report.Total.Milliseconds, report.Total.RoundTrips));
        Assert.Equal(call, TimeFigures.Saved(stored, seconds));
    }

    [Fact]
    public void TurnMilliseconds_OfManyRoundTrips_DoNotOverflow() => Assert.Equal(6_000_000_000_000, new TimeSaved(0, 0, 10_000_000, 600).TurnMilliseconds);

    [Fact]
    public void Saved_ForACallThatReplacedNothing_IsNothingInsteadOfZero()
    {
        Assert.Null(TimeFigures.Saved(Call("read_text", 1), 6));
        Assert.Equal(0, TimeFigures.Saved(Call("build", 7) with { RepeatedRunMilliseconds = 7 }, 6));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Replay_TellsTheRecorderHowLongTheAnsweredRunTook_EveryTimeItIsAsked(bool verbatim)
    {
        var runs = new UnchangedRun();

        runs.Remember("key", "stamp", "build ok", 0, TimeSpan.FromSeconds(42));

        for (var repeat = 0; repeat < 2; repeat++)
        {
            var meter = RunMeter.Begin();

            Assert.Null(runs.Replay("build", "key", "another stamp", Stopwatch.Frequency));
            Assert.Null(meter.Answered);
            Assert.NotNull(verbatim ? runs.Verbatim("build", "key", "stamp", Stopwatch.Frequency) : runs.Replay("build", "key", "stamp", Stopwatch.Frequency));
            Assert.Equal(TimeSpan.FromSeconds(42), meter.Answered);
        }
    }

    [Fact]
    public async Task RememberedRun_IsTheTimeItWorked_WithoutTheTimeItWaitedForAnother()
    {
        const string Solution = "/work/shop/waiting.slnx";

        using var stop = new CancellationTokenSource();
        var runs = new UnchangedRun();
        var target = new WorkspaceTarget(Solution, "/work/shop", []);
        var meter = RunMeter.Begin();
        var started = Stopwatch.GetTimestamp();

        Assert.True(ActiveRuns.TryEnter(Solution, "build", string.Empty, out _, stop));

        var queued = ToolContext.SpawnedAsync(target, "build", null, static (_, _) => Task.FromResult("build ok"), TimeSpan.FromMinutes(1), null, TestContext.Current.CancellationToken);

        await Task.Delay(TimeSpan.FromMilliseconds(400), TestContext.Current.CancellationToken);
        ActiveRuns.Leave(Solution);
        Assert.Equal("build ok", await queued);

        var took = Stopwatch.GetElapsedTime(started);

        runs.Remember("key", "stamp", "build ok", 0, took);
        Assert.NotNull(runs.Replay("build", "key", "stamp", Stopwatch.Frequency));
        Assert.InRange(meter.Answered ?? took, TimeSpan.Zero, took - TimeSpan.FromMilliseconds(350));
    }

    [Theory]
    [InlineData(0, "0 s")]
    [InlineData(200, "200 ms")]
    [InlineData(45_400, "45 s")]
    [InlineData(45_900, "46 s")]
    [InlineData(59_600, "1 min")]
    [InlineData(599_600, "10 min")]
    [InlineData(172_790_000, "2 days")]
    [InlineData(90_000, "1 min 30 s")]
    [InlineData(120_000, "2 min")]
    [InlineData(725_000, "12 min")]
    [InlineData(12_000_000, "3 h 20 min")]
    [InlineData(108_000_000, "30 h")]
    [InlineData(183_600_000, "2 days 3 h")]
    [InlineData(-90_000, "-1 min 30 s")]
    public void Elapsed_ReadsLikeAPersonSaysIt_AndKeepsTheSign(long milliseconds, string expected) => Assert.Equal(expected, TimeText.Elapsed(milliseconds));

    [Theory]
    [InlineData(1, 1, 6, "1 run not repeated, 1 round trip not made at 6 s each")]
    [InlineData(0, 1_200, 6, "0 runs not repeated, 1,200 round trips not made at 6 s each")]
    [InlineData(2, 3, 0, "2 runs not repeated, 3 round trips not made, left out of the time")]
    public void Parts_NameBothSourcesWithTheirCountAndTheAssumption(int runs, int trips, int seconds, string expected) =>
        Assert.Equal(expected, TimeText.Parts(new(runs, 0, trips, seconds)));

    private static UsageSnapshot Snapshot(params CallEvent[] calls) => new(1, [.. calls.Select(static (call, index) => new IndexedCall(index, call, default))], []);

    private static CallEvent Call(string tool, long milliseconds) => new(Now, "/work/shop", "s", tool, "ok")
    {
        Client = "c",
        Version = "1",
        Milliseconds = milliseconds,
        InputCharacters = 4,
        OutputCharacters = 4,
    };
}
