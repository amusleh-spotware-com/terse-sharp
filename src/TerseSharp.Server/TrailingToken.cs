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
        var end = rest.IndexOf(' ');
        var tokens = end < 0 ? rest : rest[..end];

        foreach (var token in tokens.Split(','))
        {
            if (!IsOne(tokens[token]))
                return false;
        }

        return end < 0 || rest[end..].SequenceEqual(Preview);
    }

    private static bool IsOne(ReadOnlySpan<char> token) =>
        token is ['r', _, ..] && !token[1..].ContainsAnyExceptInRange('0', '9');
}
