using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class DateTextRuleTests
{
    private const string OlderFramework = """
        namespace System
        {
            public class Object { }
            public abstract class ValueType { }
            public abstract class Enum : ValueType { }
            public struct Void { }
            public struct Int32 { }
            public sealed class String { }
            public struct DateTime { }
            public enum DayOfWeek { Sunday, Monday }
        }
        namespace System.Globalization
        {
            public enum CalendarWeekRule { FirstDay, FirstFullWeek, FirstFourDayWeek }
            public class Calendar { public int GetWeekOfYear(DateTime time, CalendarWeekRule rule, DayOfWeek first) => 1; }
        }
        """;

    private const string IsoWeek = "int Week(Calendar calendar, DateTime day) => calendar.GetWeekOfYear(day, CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday);";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.DateText) { Policy = """{"policy":{"rules":{"dateText":{"action":"reject"}}}}""" };

    [Theory]
    [InlineData("DateTime", "yyyy-mm-dd", "reads mm in a date as minutes", "\"yyyy-MM-dd\"")]
    [InlineData("DateTime", "mm/dd/yyyy", "reads mm in a date as minutes", "\"MM/dd/yyyy\"")]
    [InlineData("DateTimeOffset", "yyyymmddHHmmss", "reads mm in a date as minutes", "\"yyyyMMddHHmmss\"")]
    [InlineData("DateOnly", "dd/mm/yyyy", "reads mm in a date as minutes", "\"dd/MM/yyyy\"")]
    [InlineData("DateTime", "yyyy-MM-dd HH:MM", "reads MM after the hour as the month", "\"yyyy-MM-dd HH:mm\"")]
    [InlineData("TimeOnly", "HHMMss", "reads MM after the hour as the month", "\"HHmmss\"")]
    [InlineData("DateTime", "yyyy-MM-dd hh:mm", "reads hh as a 12-hour clock without tt, so 15:04 loses its afternoon", "\"yyyy-MM-dd HH:mm\"")]
    [InlineData("DateTime", "YYYY-MM-DD", "prints YYYY as plain letters, because the specifier is yyyy", "\"yyyy-MM-dd\"")]
    [InlineData("DateTime", "yyyy-MM-DD", "prints DD as plain letters, because the specifier is dd", "\"yyyy-MM-dd\"")]
    [InlineData("DateOnly", "yyyy-MM-dd HH:mm", "puts HH in a DateOnly format, which throws", "drop the time letters, or format a DateTime")]
    [InlineData("TimeOnly", "dd HH:mm", "puts dd in a TimeOnly format, which throws", "drop the date letters, or format a DateTime")]
    [InlineData("TimeSpan", "hh:mm", "has a bare ':' in a TimeSpan format, which throws", "@\"hh\\:mm\"")]
    [InlineData("TimeSpan", "d.hh", "has a bare '.' in a TimeSpan format, which throws", "@\"d\\.hh\"")]
    [InlineData("TimeSpan", "HH\\:mm", "has a bare 'HH' in a TimeSpan format, which throws", "@\"hh\\:mm\"")]
    public void Findings_ForAFormatThatSaysSomethingElse_OffersTheFormat(string type, string format, string measured, string fix) =>
        AssertFound(Formatted(type, format), measured, fix);

    [Theory]
    [InlineData("DateTime", "yyyy-MM-dd HH:mm:ss")]
    [InlineData("DateTime", "HH:mm dd/MM/yyyy")]
    [InlineData("DateTime", "hh:mm tt")]
    [InlineData("DateTime", "mm:ss")]
    [InlineData("DateTime", "hh")]
    [InlineData("DateTime", "O")]
    [InlineData("DateTime", "HH'h'mm")]
    [InlineData("DateTime", "MMMM d, yyyy")]
    [InlineData("DateTime", "yyyy-MM-ddTHH:mm:ss.fffK")]
    [InlineData("DateOnly", "dd/MM/yyyy")]
    [InlineData("TimeOnly", "HH:mm")]
    [InlineData("TimeSpan", "hh\\:mm\\:ss")]
    [InlineData("TimeSpan", "hh'h'mm")]
    [InlineData("TimeSpan", "%h")]
    [InlineData("TimeSpan", "c")]
    [InlineData("int", "mm:dd")]
    public void Findings_ForAFormatThatFitsItsType_IsSilent(string type, string format) => AssertSilent(Formatted(type, format));

    [Theory]
    [InlineData("DateTime Read(string text) => DateTime.ParseExact(text, \"yyyy-mm-dd\", CultureInfo.InvariantCulture);", "reads mm in a date as minutes", "\"yyyy-MM-dd\"")]
    [InlineData("TimeSpan Read(string text) => TimeSpan.ParseExact(text, \"hh:mm\", CultureInfo.InvariantCulture);", "has a bare ':' in a TimeSpan format, which throws", "@\"hh\\:mm\"")]
    [InlineData("const string Day = \"yyyy-mm-dd\"; string Show(DateTime day) => day.ToString(Day, CultureInfo.InvariantCulture);", "reads mm in a date as minutes", "\"yyyy-MM-dd\"")]
    [InlineData("string Show(DateTime day) => FormattableString.Invariant($\"{day:yyyy-mm-dd}\");", "reads mm in a date as minutes", "\"yyyy-MM-dd\"")]
    public void Findings_ForAWrongFormatInAnotherPlace_OffersTheFormat(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("string Show(DateTime day) => day.ToString(\"dd/MM/yyyy\");", "day", "dd/MM/yyyy", "day.ToString(\"dd/MM/yyyy\", CultureInfo.InvariantCulture)")]
    [InlineData("string Show(TimeOnly time) => time.ToString(\"HH:mm\", null);", "time", "HH:mm", "time.ToString(\"HH:mm\", CultureInfo.InvariantCulture)")]
    [InlineData("string? Show(DateOnly? day) => day?.ToString(\"yyyy\");", "the date", "yyyy", ".ToString(\"yyyy\", CultureInfo.InvariantCulture)")]
    [InlineData("string Show(DateTime day) => $\"on {day:yyyy-MM-dd}\";", "day", "yyyy-MM-dd", "{day.ToString(\"yyyy-MM-dd\", CultureInfo.InvariantCulture)}")]
    [InlineData("string Show(DateTime? day) => $\"{day:HH:mm}\";", "day", "HH:mm", "{day?.ToString(\"HH:mm\", CultureInfo.InvariantCulture)}")]
    public void Findings_ForAFormatWithoutACulture_NamesTheCulture(string member, string value, string format, string fix) =>
        AssertFound(member, $"formats {value} as \"{format}\" by the current culture", fix);

    [Fact]
    public void Findings_ForAWrongFormatWithoutACulture_ReportsBothAndCorrectsTheFormatInEach()
    {
        var findings = Probe.Findings(Class("string Show(DateTime day) => day.ToString(\"yyyy-mm-dd\");"));

        Assert.Equal(["reads mm in a date as minutes", "formats day as \"yyyy-mm-dd\" by the current culture"], findings.Select(static finding => finding.Measured));
        Assert.Equal(["\"yyyy-MM-dd\"", "day.ToString(\"yyyy-MM-dd\", CultureInfo.InvariantCulture)"], findings.Select(static finding => finding.Fix));
    }

    [Theory]
    [InlineData("string Show(DateTime day) => day.ToString(\"yy-MM\");")]
    [InlineData("string Show(DateTime day) => day.ToString(\"o\");")]
    [InlineData("string Show(DateTime day) => day.ToString(\"dd/MM/yyyy\", CultureInfo.CurrentCulture);")]
    [InlineData("string Show(TimeSpan span) => span.ToString(@\"hh\\:mm\");")]
    [InlineData("string Show(DateTime day) => string.Create(CultureInfo.InvariantCulture, $\"{day:yyyy-MM-dd}\");")]
    [InlineData("string Show(DateTime day) => FormattableString.Invariant($\"{day:yyyy-MM-dd}\");")]
    [InlineData("string Show(int number) => $\"{number:00:00}\";")]
    [InlineData("string Show(DateTime day) => string.Format(\"{0:yyyy-mm-dd}\", day);")]
    [InlineData("object Show(IQueryable<DateTime> all) => all.Select(day => day.ToString(\"dd/MM/yyyy\"));")]
    public void Findings_ForAFormatThatNamesItsCultureOrNeedsNone_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("DateTimeOffset", "day", "whose offset is not known to be zero", PolicyAction.Warn)]
    [InlineData("DateTime", "DateTime.Now", "which is local time", PolicyAction.Reject)]
    public void Findings_ForAZAfterATimeThatIsNotUtc_ConvertsItFirst(string type, string value, string reason, PolicyAction action)
    {
        var member = $"string Show({type} day) => {value}.ToString(\"yyyy-MM-ddTHH:mm:ssZ\", CultureInfo.InvariantCulture);";

        AssertFound(member, $"prints Z after {value}, {reason}", value + ".ToUniversalTime().ToString(\"yyyy-MM-ddTHH:mm:ssZ\", CultureInfo.InvariantCulture)");
        Assert.Equal(action, Assert.Single(Probe.Findings(Class(member))).Action);
    }

    [Theory]
    [InlineData("string Show() => DateTime.UtcNow.ToString(\"HH:mm'Z'\", CultureInfo.InvariantCulture);")]
    [InlineData("string Show(DateTimeOffset day) => day.ToUniversalTime().ToString(\"HH:mmZ\", CultureInfo.InvariantCulture);")]
    [InlineData("string Show(DateTime createdUtc) => createdUtc.ToString(\"HH:mmZ\", CultureInfo.InvariantCulture);")]
    [InlineData("string Show() { var now = DateTime.UtcNow; return now.ToString(\"HH:mmZ\", CultureInfo.InvariantCulture); }")]
    [InlineData("string Show(TimeProvider time) => time.GetUtcNow().ToString(\"HH:mmZ\", CultureInfo.InvariantCulture);")]
    [InlineData("string Show(DateTime day) => day.ToString(\"HH:mmZ\", CultureInfo.InvariantCulture);")]
    public void Findings_ForAZAfterUtcOrAnUnknownKind_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("DateTime Read(string text) => DateTime.Parse(text);", "DateTime.Parse", "DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)")]
    [InlineData("bool Read(string text, out DateTime day) => DateTime.TryParse(text, out day);", "DateTime.TryParse", "DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out day)")]
    [InlineData("DateTimeOffset Read(string text) => DateTimeOffset.Parse(text);", "DateTimeOffset.Parse", "DateTimeOffset.Parse(text, CultureInfo.InvariantCulture)")]
    [InlineData("bool Read(string text, out DateOnly day) => DateOnly.TryParse(text, out day);", "DateOnly.TryParse", "DateOnly.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out day)")]
    [InlineData("DateOnly Read(string text) => DateOnly.ParseExact(text, \"yyyy-MM-dd\");", "DateOnly.ParseExact", "DateOnly.ParseExact(text, \"yyyy-MM-dd\", CultureInfo.InvariantCulture)")]
    [InlineData("DateTime Read(string text) => DateTime.ParseExact(text, \"yyyy-MM-dd\", null);", "DateTime.ParseExact", "DateTime.ParseExact(text, \"yyyy-MM-dd\", CultureInfo.InvariantCulture)")]
    [InlineData("bool Read(string text, out TimeOnly time) => TimeOnly.TryParseExact(text, \"HH:mm\", null, DateTimeStyles.AllowWhiteSpaces, out time);", "TimeOnly.TryParseExact", "TimeOnly.TryParseExact(text, \"HH:mm\", CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out time)")]
    public void Findings_ForAParseWithoutACulture_NamesTheCulture(string member, string call, string fix) =>
        AssertFound(member, call + " reads the text by the current culture", fix + " - write CultureInfo.CurrentCulture for text a person types");

    [Theory]
    [InlineData("DateTime Read(string text) => DateTime.Parse(text, CultureInfo.InvariantCulture);", "DateTime.Parse without DateTimeStyles turns a time in UTC into local time", "DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)")]
    [InlineData("DateTime Read(string text) => DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);", "AssumeUniversal without AdjustToUniversal returns local time", "DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal")]
    public void Findings_ForAParseThatReturnsLocalTime_AddsTheStyle(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("DateTime Read(string text) => DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);")]
    [InlineData("DateTime Read(string text) => DateTime.Parse(text, CultureInfo.InvariantCulture).ToUniversalTime();")]
    [InlineData("DateTime Read(string text) => DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);")]
    [InlineData("DateTimeOffset Read(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);")]
    [InlineData("DateOnly Read(string text, IFormatProvider culture) => DateOnly.Parse(text, culture);")]
    [InlineData("TimeSpan Read(string text) => TimeSpan.Parse(text);")]
    [InlineData("int Read(string text) => int.Parse(text);")]
    [InlineData("object Read(IQueryable<string> all) => all.Select(text => DateTime.Parse(text));")]
    public void Findings_ForAParseThatSaysHow_IsSilent(string member) => AssertSilent(member);

    [Fact]
    public void Findings_ForIsoWeeksByHand_OffersIsoWeek() => AssertFound(
        IsoWeek,
        "counts ISO weeks with GetWeekOfYear, which gives week 53 to days of week 1",
        "ISOWeek.GetWeekOfYear(day)");

    [Fact]
    public void Findings_ForIsoWeeksBeforeIsoWeekExists_IsSilent()
    {
        var probe = Probe with { References = [], Others = [OlderFramework] };

        Assert.Empty(probe.Findings(Class(IsoWeek)));
    }

    [Fact]
    public void Findings_ForWeeksThatStartOnSunday_IsSilent() =>
        AssertSilent("int Week(Calendar calendar, DateTime day) => calendar.GetWeekOfYear(day, CalendarWeekRule.FirstDay, DayOfWeek.Sunday);");

    [Theory]
    [InlineData("double Stamp(DateTime day) => (day - new DateTime(1970, 1, 1)).TotalSeconds;", "new DateTime(1970, 1, 1)", "new DateTimeOffset(day).ToUnixTimeSeconds()")]
    [InlineData("double Stamp(DateTime day) { var epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc); return (day - epoch).TotalMilliseconds; }", "epoch", "new DateTimeOffset(day).ToUnixTimeMilliseconds()")]
    [InlineData("DateTime Read(long stamp) => new DateTime(1970, 1, 1).AddSeconds(stamp);", "new DateTime(1970, 1, 1)", "DateTimeOffset.FromUnixTimeSeconds(stamp).UtcDateTime")]
    public void Findings_ForUnixTimeByHand_OffersTheConversion(string member, string epoch, string fix) =>
        AssertFound(member, "counts Unix time by hand from " + epoch, fix);

    [Theory]
    [InlineData("double Wait(DateTime a, DateTime b) => (b - a).TotalSeconds;")]
    [InlineData("double Wait(DateTime day) => (day - new DateTime(2000, 1, 1)).TotalSeconds;")]
    [InlineData("DateTime Read(double stamp) => new DateTime(1970, 1, 1).AddSeconds(stamp);")]
    [InlineData("DateTime Next(DateTime day) => day.AddSeconds(30);")]
    public void Findings_ForOtherSeconds_IsSilent(string member) => AssertSilent(member);

    private static string Formatted(string type, string format) => $"string Show({type} value) => value.ToString(@\"{format}\", CultureInfo.InvariantCulture);";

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

    private static string Class(string member) => "using System;\nusing System.Globalization;\nusing System.Linq;\nclass Sample { " + member + " }";
}
