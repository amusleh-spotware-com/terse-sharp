using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct InactiveSite(DocumentId Document, string Path, int Line, string Name, string Builds)
{
    private const int Shown = 5;
    private const int NamesShown = 3;
    private const string Remedy = "load_workspace configuration= or targetFramework= loads the build that compiles them";

    public static string? LookupNote(InactiveSite[] sites) => sites is []
        ? null
        : "HEURISTIC " + Described(sites) + " - not searched; " + Remedy;

    public static string? EditWarning(InactiveSite[] sites) => sites is []
        ? null
        : "WARNING " + Described(sites) + " - this edit neither changes nor compiles them, so the build that does can fail; edit them by hand, or " + Remedy;

    private static string Described(InactiveSite[] sites)
    {
        var names = string.Join(" or ", sites.Select(static site => site.Name).Distinct(StringComparer.Ordinal).Take(NamesShown));
        var shown = string.Join(", ", sites.Take(Shown).Select(static site => string.Create(CultureInfo.InvariantCulture, $"{site.Path}:{site.Line}")));
        var more = sites.Length > Shown ? string.Create(CultureInfo.InvariantCulture, $", +{sites.Length - Shown} more") : string.Empty;
        var loaded = sites[0].Builds is { Length: > 0 } builds ? " (loaded: " + builds + ")" : string.Empty;

        return string.Create(CultureInfo.InvariantCulture, $"{sites.Length} line(s) name {names} under an #if this load does not compile{loaded}: {shown}{more}");
    }
}
