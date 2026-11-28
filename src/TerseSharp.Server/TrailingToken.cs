namespace TerseSharp.Server;

internal static class TrailingToken
{
    private const string Marker = "\nretryWith=";
    private const string Preview = " applies this preview";

    internal static string Appended(string answer, string note)
    {
        var at = answer.AsSpan().LastIndexOf(Marker, StringComparison.Ordinal);

        return at >= 0 && IsToken(answer.AsSpan(at + Marker.Length))
            ? string.Concat(answer.AsSpan(0, at + 1), note, "\n", answer.AsSpan(at + 1))
            : string.Concat(answer, "\n", note);
    }

    private static bool IsToken(ReadOnlySpan<char> rest)
    {
        if (rest is not ['r', >= '0' and <= '9', ..])
            return false;

        var end = rest[1..].IndexOfAnyExceptInRange('0', '9');

        return end < 0 || rest[(end + 1)..].SequenceEqual(Preview);
    }
}
