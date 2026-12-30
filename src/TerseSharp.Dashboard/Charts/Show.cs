using System.Globalization;

namespace TerseSharp.Dashboard.Charts;

public static class Show
{
    private const double Thousand = 1_000;
    private const double Million = 1_000_000;
    private const double Billion = 1_000_000_000;
    private const double Kilobyte = 1024;

    public static string Number(double value) => Math.Abs(value) switch
    {
        >= Billion => Scaled(value / Billion, "B"),
        >= Million => Scaled(value / Million, "M"),
        >= 10 * Thousand => Scaled(value / Thousand, "K"),
        _ => value.ToString("#,0", CultureInfo.InvariantCulture),
    };

    public static string Difference(double value) => value > 0 ? "+" + Number(value) : Number(value);

    public static string Percent(double share) => share.ToString("0%", CultureInfo.InvariantCulture);

    public static string Duration(double milliseconds) => milliseconds switch
    {
        >= 172_800_000 => (milliseconds / 86_400_000).ToString("0.0", CultureInfo.InvariantCulture) + " days",
        >= 3_600_000 => (milliseconds / 3_600_000).ToString("0.0", CultureInfo.InvariantCulture) + " h",
        >= 60_000 => (milliseconds / 60_000).ToString("0.0", CultureInfo.InvariantCulture) + " min",
        >= 1_000 => (milliseconds / 1_000).ToString("0.0", CultureInfo.InvariantCulture) + " s",
        _ => milliseconds.ToString("0", CultureInfo.InvariantCulture) + " ms",
    };

    public static string Bytes(double bytes) => bytes switch
    {
        >= Kilobyte * Kilobyte => (bytes / (Kilobyte * Kilobyte)).ToString("0.0", CultureInfo.InvariantCulture) + " MB",
        >= Kilobyte => (bytes / Kilobyte).ToString("0", CultureInfo.InvariantCulture) + " KB",
        _ => bytes.ToString("0", CultureInfo.InvariantCulture) + " B",
    };

    public static string Time(DateTimeOffset at) => at.ToString("MMM d, HH:mm:ss", CultureInfo.InvariantCulture);

    public static string Money(decimal value) => value.ToString("$#,0.00", CultureInfo.InvariantCulture);

    public static string Bucket(DateTimeOffset start, int days) => start.ToString(days switch
    {
        1 => "HH:mm",
        > 1 and <= 7 => "ddd HH:mm",
        _ => "MMM d",
    }, CultureInfo.InvariantCulture);

    public static string Words(string outcome) => string.Concat(outcome.Select(static (letter, index) => index > 0 && char.IsAsciiLetterUpper(letter)
        ? " " + char.ToLowerInvariant(letter)
        : letter.ToString()));

    private static string Scaled(double value, string unit) => value.ToString("0.#", CultureInfo.InvariantCulture) + unit;
}
