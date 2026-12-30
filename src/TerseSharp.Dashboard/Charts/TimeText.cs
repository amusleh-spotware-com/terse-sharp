using System.Globalization;
using TerseSharp.Dashboard.Contracts;

namespace TerseSharp.Dashboard.Charts;

public static class TimeText
{
    private const string Hours = "h";
    private const string Minutes = "min";

    public static string Elapsed(long milliseconds) =>
        (milliseconds < 0 ? "-" : string.Empty) + Spoken(Rounded(TimeSpan.FromMilliseconds(Math.Abs(milliseconds))));

    public static string Runs(TimeSaved saved) => Counted(saved.Runs, "run");

    public static string Trips(TimeSaved saved) => Counted(saved.RoundTrips, "round trip");

    public static string Parts(TimeSaved saved) => $"{Runs(saved)} not repeated, {Trips(saved)} not made{Assumed(saved)}";

    private static string Assumed(TimeSaved saved) => saved.SecondsPerTurn is 0
        ? ", left out of the time"
        : string.Create(CultureInfo.InvariantCulture, $" at {saved.SecondsPerTurn} s each");

    private static string Counted(int count, string noun) =>
        string.Create(CultureInfo.InvariantCulture, $"{count:#,0} {noun}{(count is 1 ? string.Empty : "s")}");

    private static TimeSpan Rounded(TimeSpan time) => time switch
    {
        { Days: > 1 } => To(time, TimeSpan.FromHours(1)),
        { TotalMinutes: >= 10 } => To(time, TimeSpan.FromMinutes(1)),
        { TotalSeconds: >= 1 } => To(time, TimeSpan.FromSeconds(1)),
        _ => time,
    };

    private static TimeSpan To(TimeSpan time, TimeSpan unit) => unit * Math.Round(time / unit, MidpointRounding.AwayFromZero);

    private static string Spoken(TimeSpan time) => time switch
    {
        { Days: > 1 } => Joined(time.Days, "days", time.Hours, Hours),
        { TotalHours: >= 1 } => Joined((int)time.TotalHours, Hours, time.Minutes, Minutes),
        { Minutes: > 9 } => Joined(time.Minutes, Minutes, 0, string.Empty),
        { Minutes: > 0 } => Joined(time.Minutes, Minutes, time.Seconds, "s"),
        { Seconds: 0, Milliseconds: > 0 } => Joined(time.Milliseconds, "ms", 0, string.Empty),
        _ => Joined(time.Seconds, "s", 0, string.Empty),
    };

    private static string Joined(int whole, string unit, int rest, string smaller) => rest is 0
        ? string.Create(CultureInfo.InvariantCulture, $"{whole} {unit}")
        : string.Create(CultureInfo.InvariantCulture, $"{whole} {unit} {rest} {smaller}");
}
