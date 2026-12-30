namespace TerseSharp.Server.Dashboard;

internal static class BuiltInShell
{
    public const int MostOfASuccess = 30_000;
    public const int PreviewOfALongSuccess = 2_000;
    public const int MostOfAFailure = 10_000;

    private const string ReportFile = ".trx";
    private const string HangCollector = "'Blame'";

    public static TextSize Shown(TextSize printed, bool failed) => (failed, printed.Characters) switch
    {
        (true, _) => printed.Cut(MostOfAFailure),
        (false, > MostOfASuccess) => printed.Cut(PreviewOfALongSuccess),
        _ => printed,
    };

    public static TextSize Printed(ReadOnlySpan<char> output)
    {
        var size = TextSize.Of(output);

        foreach (var line in output.EnumerateLines())
        {
            if (IsOurs(line))
                size -= TextSize.Of(line);
        }

        return size;
    }

    private static bool IsOurs(ReadOnlySpan<char> line) =>
        line.TrimEnd().EndsWith(ReportFile, StringComparison.OrdinalIgnoreCase) || line.Contains(HangCollector, StringComparison.Ordinal);
}
