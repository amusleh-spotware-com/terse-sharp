namespace TerseSharp.Core;

internal readonly record struct NamedLine(string Path, int Line, string Name);

internal static class NamedLines
{
    private const int Shown = 5;
    private const int NamesShown = 3;

    public static string Described(NamedLine[] lines, string where)
    {
        var names = string.Join(" or ", lines.Select(static line => line.Name).Distinct(StringComparer.Ordinal).Take(NamesShown));
        var shown = string.Join(", ", lines.Take(Shown).Select(static line => string.Create(CultureInfo.InvariantCulture, $"{line.Path}:{line.Line}")));
        var more = lines.Length > Shown ? string.Create(CultureInfo.InvariantCulture, $", +{lines.Length - Shown} more") : string.Empty;

        return string.Create(CultureInfo.InvariantCulture, $"{lines.Length} line(s) name {names} {where}: {shown}{more}");
    }

    public static string? Joined(string? first, string? second) =>
        first is null || second is null ? first ?? second : first + "\n" + second;
}
