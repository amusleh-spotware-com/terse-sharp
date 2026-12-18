namespace TerseSharp.Core;

public static class SkillBudget
{
    public const int Tokens = 27200;

    public static int Estimated(int characters) => (characters + 3) / 4;

    public static int Characters(ReadOnlySpan<char> text) => text.Length - text.Count('\r');

    public static int Used(ReadOnlySpan<char> text) => Estimated(Characters(text));

    public static string Stamp(ReadOnlySpan<char> path, bool requested, ReadOnlySpan<char> text) =>
        requested && IsShippedSkill(path) ? Rendered(text, "\n", previous: null) : string.Empty;

    public static string Trailer(ReadOnlySpan<char> path, ReadOnlySpan<char> before, ReadOnlySpan<char> after) => IsShippedSkill(path) ? string.Concat(Rendered(after, "  ", Used(before)), CutCandidates.Line(before, after)) : string.Empty;

    public static bool IsShippedSkill(ReadOnlySpan<char> path) =>
        Segment(ref path, "SKILL.md") && Segment(ref path, "Assets") && Segment(ref path, "TerseSharp.Server");

    private static bool Segment(ref ReadOnlySpan<char> path, ReadOnlySpan<char> expected)
    {
        var cut = path.LastIndexOfAny('/', '\\');
        var name = path[(cut + 1)..];
        path = cut < 0 ? [] : path[..cut];

        return name.Equals(expected, StringComparison.Ordinal);
    }

    private static string Rendered(ReadOnlySpan<char> text, string lead, int? previous)
    {
        var characters = Characters(text);
        var used = Estimated(characters);

        return used <= Tokens
            ? string.Create(CultureInfo.InvariantCulture, $"{lead}budget={Tokens} used={used} left={Tokens - used}")
            : string.Create(CultureInfo.InvariantCulture, $"{lead}budget={Tokens} used={used} over={used - Tokens} cut={characters - (Tokens * 4)} chars{(previous is null ? string.Empty : " added=")}{used - previous}");
    }
}
