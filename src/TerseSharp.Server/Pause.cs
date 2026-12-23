namespace TerseSharp.Server;

internal static class Pause
{
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(2);

    public static bool Brief(IReadOnlyList<string[]> calls)
    {
        var total = TimeSpan.Zero;

        foreach (var call in calls)
        {
            if (Length(call) is not { } length)
                return false;

            total += length;
        }

        return total <= Longest;
    }

    private static TimeSpan? Length(string[] call) => call switch
    {
        [_, ['-', 'm' or 'M', ..], var milliseconds] => Amount(milliseconds, TimeSpan.FromMilliseconds),
        [_, ['-', 's' or 'S', ..], var seconds] => Amount(seconds, TimeSpan.FromSeconds),
        [_, var argument] => Suffixed(argument),
        _ => null,
    };

    private static TimeSpan? Suffixed(string argument) => argument switch
    {
        [.. var seconds, 's'] => Amount(seconds, TimeSpan.FromSeconds),
        _ => Amount(argument, TimeSpan.FromSeconds),
    };

    private static TimeSpan? Amount(ReadOnlySpan<char> text, Func<double, TimeSpan> unit) =>
        double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) && amount < int.MaxValue ? unit(amount) : null;
}
