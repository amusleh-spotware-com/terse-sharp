using System.Globalization;
using TerseSharp.Dashboard.Charts;
using TerseSharp.Dashboard.Contracts;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.UnitTests.Dashboard;

public sealed class UsageQueryTests
{
    private const string Shop = "/work/shop";

    private static readonly DateTimeOffset Now = new(2026, 12, 30, 10, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Period_HoldsItsFirstInstantAndNow_ButNothingBeforeOrLater()
    {
        var all = Snapshot(Now.AddDays(-1).AddTicks(-1), Now.AddDays(-1), Now, Now.AddTicks(1), Now.AddYears(1));
        var report = UsageReports.Overview(all, Query(1));

        Assert.Equal(2, report.Current.Calls);
        Assert.Equal(2, report.Timeline.Sum(static bucket => bucket.Calls));
        Assert.Equal((1, 1), (report.Timeline[0].Calls, report.Timeline[^1].Calls));
        Assert.Equal(2, all.After(Now));
    }

    [Fact]
    public void Buckets_OfTheHourClocksGoBack_AreTwo_AndTogetherHoldEveryCall()
    {
        var firstTwoOClock = new DateTimeOffset(2026, 10, 25, 0, 15, 0, TimeSpan.Zero);
        var report = UsageReports.Overview(Snapshot(firstTwoOClock, firstTwoOClock.AddHours(1), firstTwoOClock.AddHours(1).AddMinutes(5)), Query(1) with { Now = firstTwoOClock.AddHours(6) });
        TimeBucket[] held = [.. report.Timeline.Where(static bucket => bucket.Calls > 0)];

        Assert.Equal([1, 2], held.Select(static bucket => bucket.Calls));
        Assert.Equal(["02:00 +02", "02:00 +01"], held.Select(static bucket => bucket.Start.ToString("HH:mm zz", CultureInfo.InvariantCulture)));
        Assert.Equal(new HourLoad(DayOfWeek.Sunday, 2, 3), Assert.Single(report.Hours, static load => load.Calls > 0));
    }

    [Theory]
    [InlineData(1, 25)]
    [InlineData(7, 29)]
    [InlineData(30, 31)]
    public void Buckets_AcrossAnHourThatDoesNotExist_HaveNoGapAndNoTwin(int days, int count)
    {
        var query = Query(days) with { Now = new(2026, 3, 29, 9, 30, 0, TimeSpan.Zero) };
        var starts = query.Buckets(UsageSnapshot.Empty);

        Assert.InRange(starts.Length, count - 1, count + 1);
        Assert.Equal(starts.Order(), starts);
        Assert.Equal(starts.Length, starts.Distinct().Count());
        Assert.All(Enumerable.Range(0, days * 48), half => Assert.Contains(query.BucketOf(query.Now.AddMinutes(-30 * half)), starts));
    }

    [Fact]
    public void Bucket_ThatIsNotWhole_SaysSo()
    {
        var timeline = UsageReports.Overview(Snapshot(Now), Query(7)).Timeline;

        Assert.Equal([0, timeline.Length - 1], timeline.Index().Where(static bucket => bucket.Item.Partial).Select(static bucket => bucket.Index));
        Assert.Equal("Wed 30, 06:00 (part)", Show.Bucket(timeline[^1], 7));
        Assert.Equal("Tue 29, 12:00", Show.Bucket(timeline[^4], 7));
        Assert.Equal(timeline.Length, timeline.Select(static bucket => Show.Bucket(bucket, 7)).Distinct(StringComparer.Ordinal).Count());
    }

    [Theory]
    [InlineData(-13.9, null)]
    [InlineData(-14, 2)]
    [InlineData(-20, 1)]
    public void PeriodBefore_IsCompared_OnlyWhenRecordingReachesBackToItsStart(double firstDay, int? calls)
    {
        var all = Snapshot(Now.AddDays(firstDay), Now.AddDays(-8), Now.AddDays(-7), Now);
        var report = UsageReports.Overview(all, Query(7));

        Assert.Equal(2, report.Current.Calls);
        Assert.Equal(calls, report.Previous?.Calls);
        Assert.Null(UsageReports.Overview(all, Query(0)).Previous);
    }

    [Fact]
    public void RecordedSince_IsTold_OnlyWhenThePeriodStartsEarlier()
    {
        var first = Now.AddDays(-3);
        var all = Snapshot(first, Now);

        Assert.Null(Query(1).RecordedSince(all));
        Assert.Equal(first, Query(7).RecordedSince(all));
        Assert.Equal(TimeSpan.FromHours(1), Query(7).RecordedSince(all)?.Offset);
        Assert.Equal(first, Query(0).RecordedSince(all));
        Assert.Null(Query(7).RecordedSince(UsageSnapshot.Empty));
    }

    [Theory]
    [InlineData(new long[] { 7 }, 7, 7)]
    [InlineData(new long[] { 40, 10, 30, 20 }, 20, 40)]
    [InlineData(new long[] { 5, 1, 3 }, 3, 5)]
    public void Speed_IsTheTimeHalfAndNinetyFivePercentOfTheCallsStayedWithin(long[] milliseconds, long median, long most) =>
        Assert.Equal(new Speed(median, most), UsageFigures.Speed(milliseconds.Select(static (time, id) => new IndexedCall(id, Call(Now) with { Milliseconds = time }, default))));

    [Fact]
    public void Speed_OfTwentyCalls_LeavesOneAboveTheSecondFigure() =>
        Assert.Equal(new Speed(10, 19), UsageFigures.Speed(Enumerable.Range(1, 20).Select(static time => new IndexedCall(time, Call(Now) with { Milliseconds = time }, default))));

    [Fact]
    public void Repositories_AreCountedAsTheyAreListed()
    {
        IndexedCall[] calls = [new(1, Call(Now) with { Repository = "/Work/Shop" }, default), new(2, Call(Now), default)];
        var all = new UsageSnapshot(1, [.. calls], [new(Now, "/work/ledger", "c", "Bash", "build")]);
        var report = UsageReports.Overview(all, Query(1));

        Assert.Equal(report.Repositories.Length, report.Current.Repositories);
        Assert.Equal(OperatingSystem.IsLinux() ? 3 : 2, report.Current.Repositories);
        Assert.Equal(OperatingSystem.IsLinux() ? 2 : 1, Assert.Single(UsageReports.Sessions(all, Query(1), []).Rows).Repositories.Length);
    }

    [Fact]
    public void Findings_KeepOlderSecurityOnes_BeyondTheNewestTwoHundred()
    {
        var security = new RuleFinding("CA2100", FindingVerdict.Warned, 1, "src/A.cs:1", "A  x");
        var plain = security with { Id = "TERSE112" };
        var all = new UsageSnapshot(1, [new(1, Call(Now.AddHours(-1)) with { Findings = [security] }, default), new(2, Call(Now) with { Findings = [.. Enumerable.Repeat(plain, 250)] }, default)], []);
        var report = UsageReports.Protection(all, Query(1));

        Assert.Equal(201, report.Findings.Length);
        Assert.Equal(1, report.Current.Protection.SecurityFindings);
        Assert.Equal(1, report.Findings.Count(static row => row.Security));
    }

    private static UsageQuery Query(int days) => new(days, null, null, Now, BerlinTime.Zone);

    private static UsageSnapshot Snapshot(params DateTimeOffset[] times) => new(1, [.. times.Select(static (at, index) => new IndexedCall(index, Call(at), default))], []);

    private static CallEvent Call(DateTimeOffset at) => new(at, Shop, "s", "read_text", "ok") { Client = "c", Version = "1", Milliseconds = 1, InputCharacters = 4, OutputCharacters = 4 };
}
