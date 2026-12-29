namespace TerseSharp.Core;

internal readonly record struct NamedLine(string Path, int Line, string Name);

internal static class NamedLines
{
    private const int Shown = 5;
    private const int NamesShown = 3;

    public static string Described(NamedLine[] lines, string where)
    {
        NamedLine[] listed = lines.Length > Shown ? [.. lines.Where(static line => !NamelessUses.IsNameless(line.Name)).Take(Shown)] : lines;

        return string.Create(CultureInfo.InvariantCulture, $"{lines.Length} line(s) {Reached(lines)} {where}{Listed(listed, lines.Length - listed.Length)}");
    }

    private static string Reached(NamedLine[] lines) =>
        (Spelled(lines, nameless: false), Spelled(lines, nameless: true)) switch
        {
            (var names, "") => "name " + names,
            ("", var shapes) => "may use it through " + shapes,
            var (names, shapes) => "name " + names + " or may use it through " + shapes,
        };

    private static string Spelled(NamedLine[] lines, bool nameless) => string.Join(
        " or ",
        lines.Select(static line => line.Name).Where(name => NamelessUses.IsNameless(name) == nameless).Distinct(StringComparer.Ordinal).Take(NamesShown));

    private static string Listed(NamedLine[] listed, int more)
    {
        if (listed is [])
            return string.Empty;

        var shown = string.Join(", ", listed.Select(static line => string.Create(CultureInfo.InvariantCulture, $"{line.Path}:{line.Line}")));

        return more is 0 ? ": " + shown : string.Create(CultureInfo.InvariantCulture, $": {shown}, +{more} more");
    }

    public static string? Joined(string? first, string? second) =>
        first is null || second is null ? first ?? second : first + "\n" + second;
}
