namespace TerseSharp.Server;

internal static class TrailingToken
{
    private const string Marker = "\nretryWith=";

    internal static string Appended(string answer, string note)
    {
        var at = answer.AsSpan().LastIndexOf(Marker, StringComparison.Ordinal);

        return at >= 0 && answer.AsSpan(at + 1).IndexOf('\n') < 0
            ? string.Concat(answer.AsSpan(0, at + 1), note, "\n", answer.AsSpan(at + 1))
            : string.Concat(answer, "\n", note);
    }
}
