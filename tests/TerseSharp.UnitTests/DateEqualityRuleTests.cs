using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class DateEqualityRuleTests
{
    private const string OlderFramework = """
        namespace System
        {
            public class Object { }
            public abstract class ValueType { }
            public struct Void { }
            public struct Boolean { }
            public struct Int32 { }
            public sealed class String { }
            public struct TimeSpan { }
            public struct DateTime
            {
                public static DateTime Now => default;
                public static TimeSpan operator -(DateTime left, DateTime right) => default;
            }
        }
        """;

    private const string NextDay = "and the start of the next day, as in value < day.AddDays(1)";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.DateEqualityAndZones) { Policy = """{"policy":{"rules":{"dateEqualityAndZones":{"action":"reject"}}}}""" };

    [Theory]
    [InlineData("TimeSpan Since(DateTimeOffset start) => DateTime.Now - start.UtcDateTime;", "DateTime.Now", "start.UtcDateTime", "DateTime.UtcNow - start.UtcDateTime")]
    [InlineData("bool Due(DateTime day) => day.ToUniversalTime() <= DateTime.Today.AddDays(1);", "DateTime.Today.AddDays(1)", "day.ToUniversalTime()", "day.ToUniversalTime() <= DateTime.UtcNow.Date.AddDays(1)")]
    [InlineData("bool Same(DateTime a, DateTime b) => a.ToLocalTime() == b.ToUniversalTime();", "a.ToLocalTime()", "b.ToUniversalTime()", "a.ToUniversalTime() == b.ToUniversalTime()")]
    [InlineData("bool Late(DateTimeOffset day) => day.LocalDateTime > DateTime.UtcNow;", "day.LocalDateTime", "DateTime.UtcNow", "day.UtcDateTime > DateTime.UtcNow")]
    public void Findings_ForLocalTimeAgainstUtc_MovesTheLocalSideToUtc(string member, string local, string utc, string fix) =>
        AssertFound(member, $"mixes {local} in local time with {utc} in UTC", fix);

    [Theory]
    [InlineData("bool Late(DateTimeOffset day) => day.ToLocalTime() < DateTimeOffset.UtcNow;")]
    [InlineData("bool Late(DateTime day) => day.ToUniversalTime() < DateTime.UtcNow;")]
    [InlineData("TimeSpan Since(DateTime start) => DateTime.UtcNow - start;")]
    [InlineData("class Clock { public DateTime Now => default; } bool Late(Clock clock) => clock.Now < DateTime.UtcNow;")]
    [InlineData("object Late(IQueryable<DateTime> all) => all.Where(day => day.ToUniversalTime() < DateTime.Now);")]
    public void Findings_ForTimesOfOneOrOfUnknownKind_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("bool Is(DateTime day) => day == DateTime.UtcNow;", "day", "DateTime.UtcNow")]
    [InlineData("bool Is(DateTime day) => DateTime.Now != day.AddHours(1);", "day.AddHours(1)", "DateTime.Now")]
    [InlineData("bool Is(DateTimeOffset day) => day == DateTimeOffset.UtcNow;", "day", "DateTimeOffset.UtcNow")]
    public void Findings_ForEqualityWithTheClock_OffersARangeOrTheDays(string member, string day, string now) =>
        AssertFound(member, $"tests {day} and {now} for equality, down to 100 nanoseconds", $"compare a range, {day} <= {now}, or the days, {day}.Date == {now}.Date");

    [Theory]
    [InlineData("bool Is(DateTime day) => day.Date == DateTime.Today;")]
    [InlineData("bool Is(DateTime day) => day.Date == DateTime.Now.Date;")]
    [InlineData("bool Is(DateTime day) => day <= DateTime.UtcNow;")]
    [InlineData("class Clock { public int Now => 1; } bool Is(Clock clock) => clock.Now == 1;")]
    [InlineData("object Is(IQueryable<DateTime> all) => all.Where(day => day == DateTime.UtcNow);")]
    public void Findings_ForDaysAndRanges_IsSilent(string member) => AssertSilent(member);

    [Fact]
    public void Findings_ForElapsedTimeByTheLocalClock_OffersTheStopwatch() => AssertFound(
        "TimeSpan Run() { var start = DateTime.Now; return DateTime.Now - start; }",
        "measures elapsed time as DateTime.Now - start, an hour off when the clocks change",
        "Stopwatch.GetElapsedTime(start), with start = Stopwatch.GetTimestamp()");

    [Fact]
    public void Findings_ForElapsedTimeBeforeGetElapsedTime_OffersTheFormThatExists()
    {
        var probe = Probe with { References = [], Others = [OlderFramework] };
        var source = "using System; class Sample { TimeSpan Run() { DateTime start = DateTime.Now; return DateTime.Now - start; } }";

        Assert.Equal("start.Elapsed, with start = Stopwatch.StartNew()", Assert.Single(probe.Findings(source)).Fix);
    }

    [Theory]
    [InlineData("TimeSpan Age(DateTime birth) => DateTime.Now - birth;")]
    [InlineData("TimeSpan Run() { var start = DateTimeOffset.Now; return DateTimeOffset.Now - start; }")]
    [InlineData("TimeSpan Run() { var start = DateTime.UtcNow; return DateTime.UtcNow - start; }")]
    public void Findings_ForADifferenceThatIsNotElapsedLocalTime_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("DateTime Make() => DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Utc);", "labels DateTime.Now, a local time, as UTC without converting it", "DateTime.UtcNow")]
    [InlineData("DateTime Make() => DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Local);", "labels DateTime.UtcNow, a UTC time, as local without converting it", "DateTime.Now")]
    [InlineData("DateTime Make(TimeZoneInfo zone) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.Now, zone);", "converts DateTime.Now from UTC, but it is local time, so the call throws", "TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone)")]
    [InlineData("DateTime Make(TimeZoneInfo zone) => TimeZoneInfo.ConvertTimeToUtc(DateTime.UtcNow, zone);", "converts DateTime.UtcNow to UTC, but it is UTC already, so the call throws", "DateTime.UtcNow")]
    [InlineData("DateTimeOffset Make() => new DateTimeOffset(DateTime.Now, TimeSpan.Zero);", "gives DateTime.Now, a local time, the offset zero, which throws outside UTC", "new DateTimeOffset(DateTime.UtcNow, TimeSpan.Zero)")]
    public void Findings_ForAClockReadOfTheOtherKind_OffersTheRightRead(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("DateTime Make() => DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);")]
    [InlineData("DateTime Make(DateTime day) => DateTime.SpecifyKind(day, DateTimeKind.Utc);")]
    [InlineData("DateTime Make(TimeZoneInfo zone) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone);")]
    [InlineData("DateTime Make() => TimeZoneInfo.ConvertTimeToUtc(DateTime.UtcNow, TimeZoneInfo.Utc);")]
    [InlineData("DateTimeOffset Make() => new DateTimeOffset(DateTime.UtcNow, TimeSpan.Zero);")]
    [InlineData("DateTimeOffset Make(TimeSpan offset) => new DateTimeOffset(DateTime.Now, offset);")]
    public void Findings_ForAConversionThatFitsTheKind_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("DateTimeOffset Make() => DateTime.MinValue;", "MinValue", "east")]
    [InlineData("DateTimeOffset Make() => new DateTimeOffset(DateTime.MinValue);", "MinValue", "east")]
    [InlineData("DateTimeOffset? Make() => DateTime.MaxValue;", "MaxValue", "west")]
    public void Findings_ForTheFirstOrLastDateConverted_OffersTheOffsetForm(string member, string name, string side) =>
        AssertFound(member, $"converts DateTime.{name} by the local offset, which throws {side} of UTC", "DateTimeOffset." + name);

    [Theory]
    [InlineData("DateTimeOffset Make(DateTime day) => day;", "day")]
    [InlineData("bool Late(DateTimeOffset end, DateTime day) => end < day.AddDays(1);", "day.AddDays(1)")]
    [InlineData("void Take(DateTimeOffset at) { } void Give(DateTime day) => Take(day);", "day")]
    [InlineData("class Disk { public DateTime LastWriteTimeUtc => default; } DateTimeOffset Make(Disk disk) => disk.LastWriteTimeUtc;", "disk.LastWriteTimeUtc")]
    public void Findings_ForAnImplicitOffset_WarnsAtMost(string member, string value)
    {
        AssertFound(
            member,
            $"converts {value} to DateTimeOffset implicitly, which reads it as local time unless its kind is UTC",
            $"new DateTimeOffset(DateTime.SpecifyKind({value}, DateTimeKind.Utc)) if it holds UTC");
        AssertWarns(member);
    }

    [Theory]
    [InlineData("DateTimeOffset Make() => DateTime.UtcNow;")]
    [InlineData("DateTimeOffset Make() => DateTime.Now;")]
    [InlineData("DateTimeOffset Make() { var now = DateTime.UtcNow; return now; }")]
    [InlineData("DateTimeOffset Make(DateTime day) => (DateTimeOffset)day;")]
    [InlineData("DateTimeOffset Make(DateTime day) => new DateTimeOffset(day);")]
    [InlineData("DateTimeOffset Make() => new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc);")]
    [InlineData("DateTimeOffset Make(DateTime day) => DateTime.SpecifyKind(day, DateTimeKind.Utc);")]
    [InlineData("DateTime Make(DateTimeOffset day) => DateTime.MinValue;")]
    [InlineData("bool Fresh(System.IO.FileInfo file, DateTimeOffset since) => file.LastWriteTimeUtc >= since;")]
    [InlineData("DateTimeOffset Make(string path) => System.IO.File.GetLastWriteTime(path);")]
    public void Findings_ForAnOffsetThatIsStatedOrKnown_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("DateTime Make() => DateTimeOffset.UtcNow.DateTime;", "DateTimeOffset.UtcNow")]
    [InlineData("DateTime Make(TimeProvider time) => time.GetUtcNow().DateTime;", "time.GetUtcNow()")]
    public void Findings_ForAUtcReadThatLosesItsKind_OffersUtcDateTime(string member, string now) =>
        AssertFound(member, "drops the UTC kind of " + now, now + ".UtcDateTime");

    [Theory]
    [InlineData("DateTime Make(DateTime utc, TimeZoneInfo zone) => utc + zone.BaseUtcOffset;", "utc")]
    [InlineData("DateTime Make(DateTime local, TimeZoneInfo zone) => local.Subtract(zone.BaseUtcOffset);", "local")]
    [InlineData("DateTime Make(DateTime utc, TimeZoneInfo zone) => utc.AddHours(zone.BaseUtcOffset.TotalHours);", "utc")]
    public void Findings_ForABaseOffsetAddedToADate_OffersTheOffsetOfThatDate(string member, string date) =>
        AssertFound(member, "shifts a date by zone.BaseUtcOffset, which leaves out daylight saving time", $"zone.GetUtcOffset({date})");

    [Theory]
    [InlineData("TimeSpan Make(TimeZoneInfo zone) => zone.BaseUtcOffset;")]
    [InlineData("TimeSpan Make(TimeZoneInfo a, TimeZoneInfo b) => a.BaseUtcOffset - b.BaseUtcOffset;")]
    [InlineData("DateTime Make(DateTime utc, TimeZoneInfo zone) => utc + zone.GetUtcOffset(utc);")]
    [InlineData("DateTime Make(DateTimeOffset day) => day.UtcDateTime;")]
    [InlineData("DateTime Make(DateTimeOffset day) => day.DateTime;")]
    public void Findings_ForOffsetsReadWithoutADate_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("int Wait(DateTime a, DateTime b) => (b - a).Seconds;", "Seconds", "30 for 90 seconds", "(b - a).TotalSeconds")]
    [InlineData("int Wait(DateTime a, DateTime b) => (b - a).Minutes;", "Minutes", "30 for 90 minutes", "(b - a).TotalMinutes")]
    [InlineData("int Wait(DateTime a, DateTime b) => b.Subtract(a).Hours;", "Hours", "1 for 25 hours", "b.Subtract(a).TotalHours")]
    [InlineData("int Wait(TimeSpan a, TimeSpan b) => (b - a).Milliseconds;", "Milliseconds", "500 for 1500 milliseconds", "(b - a).TotalMilliseconds")]
    public void Findings_ForOnePartOfADifference_OffersTheTotal(string member, string part, string example, string fix) =>
        AssertFound(member, $"reads only the {part} part of a difference, which is {example}", fix);

    [Theory]
    [InlineData("string Wait(DateTime a, DateTime b) => (b - a).Hours + \"h\" + (b - a).Minutes;")]
    [InlineData("int Wait(DateTime a, DateTime b) => (b - a).Days;")]
    [InlineData("double Wait(DateTime a, DateTime b) => (b - a).TotalSeconds;")]
    [InlineData("int Wait(TimeSpan span) => span.Seconds;")]
    public void Findings_ForPartsReadTogetherOrTotals_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("TimeSpan Wait() => new TimeSpan(30);", "30", "3")]
    [InlineData("TimeSpan Wait() => new(5);", "5", "0.5")]
    public void Findings_ForATimeSpanOfAFewTicks_OffersSecondsAndTicks(string member, string ticks, string microseconds) => AssertFound(
        member,
        $"makes a TimeSpan of {ticks} ticks, which is {microseconds} microseconds",
        $"TimeSpan.FromSeconds({ticks}) for seconds, TimeSpan.FromTicks({ticks}) for ticks");

    [Theory]
    [InlineData("TimeSpan Wait() => new TimeSpan(0);")]
    [InlineData("TimeSpan Wait() => new TimeSpan(1);")]
    [InlineData("TimeSpan Wait() => new TimeSpan(10_000_000);")]
    [InlineData("TimeSpan Wait(long ticks) => new TimeSpan(ticks);")]
    [InlineData("TimeSpan Wait() => new TimeSpan(0, 30, 0);")]
    [InlineData("Random Wait() => new(30);")]
    public void Findings_ForTicksThatAreMeant_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("DateTime End() => new DateTime(2026, 5, 1, 23, 59, 59);", "new DateTime(2026, 5, 1, 23, 59, 59)", NextDay)]
    [InlineData("TimeOnly End() => new(23, 59, 59);", "new(23, 59, 59)", NextDay)]
    [InlineData("DateTime End(DateTime day) => day.Date + new TimeSpan(0, 23, 59, 59);", "new TimeSpan(0, 23, 59, 59)", NextDay)]
    [InlineData("DateTime End(DateTime day) => day.Date.AddDays(1).AddSeconds(-1);", "day.Date.AddDays(1).AddSeconds(-1)", "day.Date.AddDays(1)")]
    public void Findings_ForADayEndedAt235959_WarnsAndOffersTheNextDay(string member, string end, string next)
    {
        AssertFound(member, $"ends the day at {end}, which leaves out its last moments", "compare with < " + next);
        AssertWarns(member);
    }

    [Theory]
    [InlineData("DateTime End(DateTime day) => day.Date.AddDays(1);")]
    [InlineData("DateTime End(DateTime day) => day.Date.AddDays(1).AddTicks(-1);")]
    [InlineData("TimeSpan Wait() => new TimeSpan(23, 59, 0);")]
    [InlineData("record Triple(int A, int B, int C); Triple End() => new(23, 59, 59);")]
    public void Findings_ForOtherDayEnds_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("DateTime Make() => new DateTime(2026, 5, 1, 8, 30, 0);", "new DateTime(2026, 5, 1, 8, 30, 0, DateTimeKind.Utc), or DateTimeKind.Local for local time")]
    [InlineData("DateTime Make(int hour) => new(2026, 5, 1, hour, 0, 0, 0);", "new(2026, 5, 1, hour, 0, 0, 0, DateTimeKind.Utc), or DateTimeKind.Local for local time")]
    public void Findings_ForAnHourWithoutAKind_WarnsAndAddsTheKind(string member, string fix)
    {
        AssertFound(member, "makes a DateTime with an hour but no kind, so nothing says whether it is UTC or local", fix);
        AssertWarns(member);
    }

    [Theory]
    [InlineData("DateTime Make() => new DateTime(2026, 5, 1);")]
    [InlineData("DateTime Make() => new DateTime(2026, 5, 1, 0, 0, 0);")]
    [InlineData("DateTime Month(DateTime day) => new DateTime(day.Year, day.Month, 1, 0, 0, 0);")]
    [InlineData("DateTime Make() => new DateTime(2026, 5, 1, 8, 30, 0, DateTimeKind.Local);")]
    [InlineData("DateTimeOffset Make(TimeSpan offset) => new DateTimeOffset(new DateTime(2026, 5, 1, 8, 30, 0), offset);")]
    [InlineData("DateTime Make(TimeZoneInfo zone) => TimeZoneInfo.ConvertTimeToUtc(new DateTime(2026, 5, 1, 8, 30, 0), zone);")]
    [InlineData("DateTimeOffset Make(TimeSpan offset) => new DateTimeOffset(2026, 5, 1, 8, 30, 0, offset);")]
    public void Findings_ForAKindThatIsStatedOrNotNeeded_IsSilent(string member) => AssertSilent(member);

    private static void AssertFound(string member, string measured, string fix)
    {
        var source = Class(member);

        Assert.Empty(Probe.Errors(source));

        var finding = Assert.Single(Probe.Findings(source));

        Assert.Equal(measured, finding.Measured);
        Assert.Equal(fix, finding.Fix);
    }

    private static void AssertWarns(string member) => Assert.Equal(PolicyAction.Warn, Assert.Single(Probe.Findings(Class(member))).Action);

    private static void AssertSilent(string member)
    {
        var source = Class(member);

        Assert.Empty(Probe.Errors(source));
        Assert.Empty(Probe.Findings(source));
    }

    private static string Class(string member) => "using System;\nusing System.Linq;\nclass Sample { " + member + " }";
}
