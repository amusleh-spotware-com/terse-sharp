using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct InactiveSite(DocumentId Document, string Path, int Line, string Name, string Builds)
{
    private const string Remedy = "load_workspace configuration= or targetFramework= loads the build that compiles them";

    public static string? LookupNote(InactiveSite[] sites) => sites is []
        ? null
        : "HEURISTIC " + Described(sites) + " - not searched; " + Remedy;

    public static string? EditWarning(InactiveSite[] sites) => sites is []
        ? null
        : "WARNING " + Described(sites) + " - this edit neither changes nor compiles them, so the build that does can fail; edit them by hand, or " + Remedy;

    private static string Described(InactiveSite[] sites)
    {
        var loaded = sites[0].Builds is { Length: > 0 } builds ? " (loaded: " + builds + ")" : string.Empty;

        return NamedLines.Described(Array.ConvertAll(sites, static site => new NamedLine(site.Path, site.Line, site.Name)), "under an #if this load does not compile" + loaded);
    }
}
