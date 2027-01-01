namespace TerseSharp.Core;

public sealed record PlannedOrigin(string? Base, IReadOnlyList<string> Usings, bool Overwrite = false)
{
    public static PlannedOrigin Edited(string text) => new(text, []);

    public PlannedOrigin Needing(IReadOnlyList<string> usings) => usings is [] ? this : this with { Usings = [.. Usings.Union(usings, StringComparer.Ordinal)] };
}
