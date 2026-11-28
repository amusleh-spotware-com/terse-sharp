namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static bool Braced(string text) =>
        text.Contains('{', StringComparison.Ordinal)
        && Array.Exists(Words(text), word => word.Contains('{', StringComparison.Ordinal) && Sourced(Alternatives(word)));

    private static List<string> Alternatives(string word)
    {
        var expansions = new List<string>(2);

        BraceExpansion.Into(word.Trim('"', '\''), expansions);

        return expansions;
    }

    private static bool Sourced(List<string> expansions) =>
        expansions.Count > BraceExpansion.MaxAlternatives || expansions.Exists(expansion => Tokens(expansion).Any(IsDotNet));
}
