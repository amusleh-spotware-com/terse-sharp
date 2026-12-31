using System.Globalization;
using TerseSharp.Dashboard.Contracts;

namespace TerseSharp.Dashboard.Charts;

public static class Show
{
    private const double Thousand = 1_000;
    private const double Million = 1_000_000;
    private const double Billion = 1_000_000_000;
    private const double Kilobyte = 1024;
    private const double RoundsUpToOne = 0.99995;
    private const double Second = 1_000;
    private const double Minute = 60 * Second;
    private const double Hour = 60 * Minute;
    private const double Day = 24 * Hour;
    private const double HalfOfATenth = 0.05;
    private const double HalfAPercent = 0.005;

    public static string Number(double value) => Math.Abs(value) switch
    {
        >= Billion * RoundsUpToOne => Scaled(value / Billion, "B"),
        >= Million * RoundsUpToOne => Scaled(value / Million, "M"),
        >= 10 * Thousand => Scaled(value / Thousand, "K"),
        _ => value.ToString("#,0", CultureInfo.InvariantCulture),
    };

    public static string Difference(double value) => value > 0 ? "+" + Number(value) : Number(value);

    public static string Count(long count, string one, string many) => Number(count) + " " + (count is 1 ? one : many);

    public static string Percent(double share) => share switch
    {
        > 0 and < HalfAPercent => "Under 1%",
        >= 1 - HalfAPercent and < 1 => "Over 99%",
        _ => share.ToString("0%", CultureInfo.InvariantCulture),
    };

    public static string Duration(double milliseconds) => milliseconds switch
    {
        >= (2 * Day) - (HalfOfATenth * Hour) => Tenths(milliseconds / Day, " days"),
        >= Hour - (HalfOfATenth * Minute) => Tenths(milliseconds / Hour, " h"),
        >= Minute - (HalfOfATenth * Second) => Tenths(milliseconds / Minute, " min"),
        >= Second => Tenths(milliseconds / Second, " s"),
        _ => milliseconds.ToString("0", CultureInfo.InvariantCulture) + " ms",
    };

    public static string Bytes(double bytes) => bytes switch
    {
        >= (Kilobyte - HalfOfATenth) * Kilobyte * Kilobyte => Tenths(bytes / (Kilobyte * Kilobyte * Kilobyte), " GB"),
        >= (Kilobyte - 0.5) * Kilobyte => Tenths(bytes / (Kilobyte * Kilobyte), " MB"),
        >= Kilobyte => (bytes / Kilobyte).ToString("0", CultureInfo.InvariantCulture) + " KB",
        _ => bytes.ToString("0", CultureInfo.InvariantCulture) + " B",
    };

    public static string Memory(MemoryShare share) => share.Estimated ? "about " + Bytes(share.Bytes) : Bytes(share.Bytes);

    public static string Time(DateTimeOffset at) => at.ToString("MMM d, HH:mm:ss", CultureInfo.InvariantCulture);

    public static string Since(DateTimeOffset at) => at.ToString("MMM d, HH:mm", CultureInfo.InvariantCulture);

    public static string Money(decimal value) => value.ToString("$#,0.00", CultureInfo.InvariantCulture);

    public static string Bucket(TimeBucket bucket, int days) => bucket.Start.ToString(days switch
    {
        1 => "ddd HH:mm",
        > 1 and <= 7 => "ddd d, HH:mm",
        _ => "MMM d",
    }, CultureInfo.InvariantCulture) + (bucket.Partial ? " (part)" : string.Empty);

    public static string Per(int days) => days switch
    {
        1 => "per hour",
        > 1 and <= 7 => "per 6 hours",
        _ => "per day",
    };

    public static string Words(string outcome) => string.Concat(outcome.Select(static (letter, index) => index > 0 && char.IsAsciiLetterUpper(letter)
        ? " " + char.ToLowerInvariant(letter)
        : letter.ToString()));

    private static string Tenths(double value, string unit) => value.ToString("0.0", CultureInfo.InvariantCulture) + unit;

    private static string Scaled(double value, string unit) => value.ToString("0.#", CultureInfo.InvariantCulture) + unit;
}
