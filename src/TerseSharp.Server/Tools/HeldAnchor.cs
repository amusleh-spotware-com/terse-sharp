namespace TerseSharp.Server.Tools;

internal static class HeldAnchor
{
    public static IReadOnlyList<string>? For(string[]? add, string? container, RejectedEdit held) =>
        add is null && container is null && held.Add.Count > 0 ? held.Targets : null;

    public static string? File(string? path, RejectedEdit? held) => path ?? held?.Path;

    public static string? Clash(bool append, RejectedEdit? held, string? path) =>
        (append, held, path) is (true, { } kept, { Length: > 0 }) && !string.Equals(kept.Path, path, StringComparison.OrdinalIgnoreCase)
            ? Errors.Invalid("path= beside append=true would resolve the names the token holds in another file", "drop path=, and address the appended symbolIds= by documentation id or qualified name").Render()
            : null;
}
