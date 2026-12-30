namespace TerseSharp.UnitTests.Dashboard;

internal static class BerlinTime
{
    private const int LastWeek = 5;

    public static TimeZoneInfo Zone { get; } = TimeZoneInfo.CreateCustomTimeZone(
        "berlin-as-of-2026",
        TimeSpan.FromHours(1),
        "Berlin",
        "Berlin",
        "Berlin summer",
        [TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1), Changes(month: 3, hour: 2), Changes(month: 10, hour: 3))]);

    private static TimeZoneInfo.TransitionTime Changes(int month, int hour) =>
        TimeZoneInfo.TransitionTime.CreateFloatingDateRule(DateTime.MinValue.AddHours(hour), month, LastWeek, DayOfWeek.Sunday);
}
