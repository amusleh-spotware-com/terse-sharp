using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class CalendarMathRuleTests
{
    private static readonly CodeRuleProbe Probe = new(PolicyRule.CalendarMath) { Policy = """{"policy":{"rules":{"calendarMath":{"action":"reject"}}}}""" };

    [Theory]
    [InlineData("double Age(DateTime birth, DateTime today) => (today - birth).TotalDays / 365;", "birth", "today", "365")]
    [InlineData("int Age(DateTime birth, DateTime today) => (int)((today - birth).TotalDays / 365.25);", "birth", "today", "365.25")]
    [InlineData("int Age(DateTime birth, DateTime today) => (int)(today - birth).TotalDays / 366;", "birth", "today", "366")]
    [InlineData("int Age(DateTimeOffset birth, DateTimeOffset today) => today.Subtract(birth).Days / 365;", "birth", "today", "365")]
    [InlineData("int Age(DateOnly birth, DateOnly today) => (today.DayNumber - birth.DayNumber) / 365;", "birth", "today", "365")]
    [InlineData("int Age(DateTime birth, DateTime today) { var days = (today - birth).Days; return days / 365; }", "birth", "today", "365")]
    [InlineData("double Age(DateTime birth, DateTime today) { var age = today - birth; return age.TotalDays / 365; }", "birth", "today", "365")]
    [InlineData("const double Year = 365.25; double Age(DateTime birth, DateTime today) => (today - birth).TotalDays / Year;", "birth", "today", "Year")]
    [InlineData("DateTime Birth() => default; double Age() => (DateTime.UtcNow - Birth()).TotalDays / 365;", "start", "DateTime.UtcNow", "365")]
    public void Findings_ForYearsCountedInDays_GivesTheWholeIdiom(string member, string from, string to, string divisor) =>
        AssertFound(member, $"counts years as the days from {from} to {to} divided by {divisor}", Years(from, to));

    [Theory]
    [InlineData("int Term(DateTime start, DateTime end) => (end - start).Days / 30;", "30")]
    [InlineData("double Term(DateTime start, DateTime end) => (end - start).TotalDays / 31;", "31")]
    public void Findings_ForMonthsCountedInDays_GivesTheWholeIdiom(string member, string divisor) =>
        AssertFound(
            member,
            "counts months as the days from start to end divided by " + divisor,
            "var months = (end.Year - start.Year) * 12 + end.Month - start.Month; if (end < start.AddMonths(months)) months--");

    [Theory]
    [InlineData("double Weeks(DateTime a, DateTime b) => (b - a).TotalDays / 7;")]
    [InlineData("double Rate(DateTime a, DateTime b) => (b - a).TotalHours / 30;")]
    [InlineData("double Share(TimeSpan uptime) => uptime.TotalDays / 30;")]
    [InlineData("int Share(int days) => days / 365;")]
    [InlineData("object Old(IQueryable<DateTime> all, DateTime now) => all.Where(day => (now - day).TotalDays / 365 > 1);")]
    public void Findings_ForAnotherDivision_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("int Age(DateTime birth, DateTime today) => today.Year - birth.Year;")]
    [InlineData("int Age(DateOnly birth, DateOnly today) { return today.Year - birth.Year; }")]
    public void Findings_ForADifferenceOfYears_WarnsAtMost(string member)
    {
        AssertFound(member, "takes today.Year - birth.Year for the years between the dates", Years("birth", "today"));
        Assert.Equal(PolicyAction.Warn, Assert.Single(Probe.Findings(Class(member))).Action);
    }

    [Theory]
    [InlineData("int Age(DateTime a, DateTime b) { var years = b.Year - a.Year; if (b < a.AddYears(years)) years--; return years; }")]
    [InlineData("int Age(DateTime a, DateTime b) => b.Year - a.Year - (b.DayOfYear < a.DayOfYear ? 1 : 0);")]
    [InlineData("int Months(DateTime a, DateTime b) => (b.Year - a.Year) * 12 + b.Month - a.Month;")]
    [InlineData("int Total(int[] totals, DateTime a, DateTime b) => totals[b.Year - a.Year];")]
    [InlineData("bool Crosses(DateTime a, DateTime b) => (b.Year - a.Year) != 0;")]
    [InlineData("int Before(DateTime a) => a.Year - 1;")]
    [InlineData("record Car(int Year); int Newer(Car a, Car b) => a.Year - b.Year;")]
    [InlineData("object Old(IQueryable<DateTime> all, DateTime now) => all.Where(day => now.Year - day.Year > 1);")]
    public void Findings_ForYearsThatAreCorrectedOrCalendarYears_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("DateTime Renew(DateTime day) => new DateTime(day.Year + 5, day.Month, day.Day);", "day", "day.Date.AddYears(5)")]
    [InlineData("DateOnly Renew(DateOnly day) => new(day.Year + 5, day.Month, day.Day);", "day", "day.AddYears(5)")]
    [InlineData("DateTime Renew(DateTime day, int count) => new DateTime(day.Year - count, day.Month, day.Day, day.Hour, day.Minute, day.Second, day.Kind);", "day", "day.AddYears(-count)")]
    [InlineData("DateTime Next(DateTime birth, DateTime today) => new(today.Year + 1, birth.Month, birth.Day);", "birth", "birth.Date.AddYears(today.Year + 1 - birth.Year)")]
    public void Findings_ForAYearMovedThroughAConstructor_OffersAddYears(string member, string date, string fix) =>
        AssertFound(member, $"moves {date} to another year through a constructor, which throws for 29 February", fix);

    [Theory]
    [InlineData("DateTime First(DateTime day) => new DateTime(day.Year + 1, day.Month, 1);")]
    [InlineData("DateTime Same(DateTime day) => new DateTime(day.Year, day.Month, day.Day);")]
    [InlineData("DateTime Renew(DateTime day) => new DateTime(day.Year + 1, day.Month, Math.Min(day.Day, 28));")]
    [InlineData("DateTime Renew(DateTime day) => DateTime.IsLeapYear(day.Year + 1) ? new DateTime(day.Year + 1, day.Month, day.Day) : day;")]
    [InlineData("record Triple(int A, int B, int C); Triple Renew(DateTime day) => new Triple(day.Year + 1, day.Month, day.Day);")]
    public void Findings_ForAConstructorThatCannotMeet29February_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("DateTime Renew(DateTime day, int years) => day.AddDays(365 * years);", "365 * years", "day.AddYears(years)")]
    [InlineData("DateTime Renew(DateTime day, int years) => day.AddDays(years * 365.25);", "years * 365.25", "day.AddYears(years)")]
    [InlineData("DateOnly Renew(DateOnly day, int years) => day.AddDays(-365 * years);", "-365 * years", "day.AddYears(-years)")]
    [InlineData("DateTimeOffset? Renew(DateTimeOffset? day) => day?.AddDays(366 * 2);", "366 * 2", ".AddYears(2)")]
    public void Findings_ForYearsAddedAsDays_OffersAddYears(string member, string product, string fix) =>
        AssertFound(member, $"adds {product} days instead of years", fix);

    [Theory]
    [InlineData("DateTime Next(DateTime day) => day.AddDays(365);")]
    [InlineData("DateTime Next(DateTime day, int weeks) => day.AddDays(7 * weeks);")]
    [InlineData("DateTime Next(DateTime day, double years) => day.AddDays(365 * years);")]
    [InlineData("class Plan { public Plan AddDays(int days) => this; } Plan Next(Plan plan, int years) => plan.AddDays(365 * years);")]
    public void Findings_ForOtherDaysAdded_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("DateTime Next(DateTime day) => day.AddMonths(1).AddMonths(2);", 2, "day.AddMonths(1 + 2)")]
    [InlineData("DateTime Next(DateTime day) => day.AddMonths(1).AddMonths(1).AddMonths(1);", 3, "day.AddMonths(1 + 1 + 1)")]
    [InlineData("DateOnly Next(DateOnly day, int years) => day.AddYears(years).AddYears(1);", 2, "day.AddYears(years + 1)")]
    [InlineData("DateTime Next(DateTime day, int years, int months) => day.AddYears(years).AddMonths(months - 1);", 2, "day.AddMonths(12 * years + (months - 1))")]
    public void Findings_ForChainedMonths_OffersOneStep(string member, int steps, string fix) =>
        AssertFound(member, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"adds months or years in {steps} steps from day, and each step can cut the day"), fix);

    [Theory]
    [InlineData("DateTime Next(DateTime day) => day.AddMonths(1).AddDays(-1);")]
    [InlineData("DateTime Next(int year) => new DateTime(year, 1, 1).AddYears(1).AddMonths(1);")]
    [InlineData("DateTime Next(int year) { var first = new DateTime(year, 1, 1); return first.AddMonths(1).AddMonths(1); }")]
    [InlineData("class Plan { public Plan AddMonths(int count) => this; } Plan Next(Plan plan) => plan.AddMonths(1).AddMonths(1);")]
    public void Findings_ForStepsThatCannotCutTheDay_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("DateTime Last(DateTime start, DateTime end) { var due = start; while (due < end) due = due.AddMonths(1); return due; }", "AddMonths", "start.AddMonths(step)")]
    [InlineData("void Each(DateTime start, DateTime end) { for (var due = start; due < end; due = due.AddMonths(3)) { } }", "AddMonths", "start.AddMonths(3 * step)")]
    [InlineData("DateTime Last(DateTime due, int[] terms) { foreach (var term in terms) { due = due.AddYears(term); } return due; }", "AddYears", "first.AddYears(total)")]
    public void Findings_ForAStepRepeatedInALoop_CountsFromTheFirstDateAndWarnsAtMost(string member, string method, string fix)
    {
        AssertFound(member, $"repeats {method} on its own result in a loop, so a day cut once stays cut", "count the steps from the first date: " + fix);
        Assert.Equal(PolicyAction.Warn, Assert.Single(Probe.Findings(Class(member))).Action);
    }

    [Theory]
    [InlineData("void Each(DateTime end) { for (var month = new DateTime(2026, 1, 1); month < end; month = month.AddMonths(1)) { } }")]
    [InlineData("void Each(DateTime end) { var start = new DateTime(2026, 1, 1); for (var month = start; month < end; month = month.AddMonths(1)) { } }")]
    [InlineData("DateTime First(DateTime day) => day; void Each(DateTime day, DateTime end) { var month = First(day); while (month < end) month = month.AddMonths(1); }")]
    [InlineData("void Each(DateTime day, DateTime end) { day = new DateTime(day.Year, day.Month, 1); while (day < end) day = day.AddMonths(1); }")]
    [InlineData("void Each(DateTime[] days) { foreach (var day in days) { var due = day; due = due.AddMonths(1); Console.WriteLine(due); } }")]
    [InlineData("DateTime Next(DateTime day) { day = day.AddMonths(1); return day; }")]
    [InlineData("void Each(DateTime day, DateTime end) { while (day < end) day = day.AddDays(1); }")]
    public void Findings_ForALoopThatKeepsItsDay_IsSilent(string member) => AssertSilent(member);

    private static string Years(string from, string to) => $"var years = {to}.Year - {from}.Year; if ({to} < {from}.AddYears(years)) years--";

    private static void AssertFound(string member, string measured, string fix)
    {
        var source = Class(member);

        Assert.Empty(Probe.Errors(source));

        var finding = Assert.Single(Probe.Findings(source));

        Assert.Equal(measured, finding.Measured);
        Assert.Equal(fix, finding.Fix);
    }

    private static void AssertSilent(string member)
    {
        var source = Class(member);

        Assert.Empty(Probe.Errors(source));
        Assert.Empty(Probe.Findings(source));
    }

    private static string Class(string member) => "using System;\nusing System.Linq;\nclass Sample { " + member + " }";
}
