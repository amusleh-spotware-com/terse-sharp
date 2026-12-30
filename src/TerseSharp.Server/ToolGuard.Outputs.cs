namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static List<ShellRedirect> Files(string segment) =>
        ShellRedirect.Read(segment).FindAll(static redirect => !IsDevice(redirect.Target));

    private static bool IsDevice(string target) =>
        target.StartsWith("/dev/", StringComparison.Ordinal) || Sinks.Contains(target, StringComparer.OrdinalIgnoreCase);

    private static string? StdoutFile(string segment) => Chosen(Files(segment).FindAll(static redirect => redirect.Stdout));

    private static string RedirectTarget(string segment) => Chosen(ShellRedirect.Read(segment)) ?? string.Empty;

    private static string? Chosen(List<ShellRedirect> redirects) => redirects is []
        ? null
        : redirects[Math.Max(0, redirects.FindIndex(static redirect => IsSourceName(redirect.Target)))].Target;

    private static bool IsSourceName(string name) =>
        IsDotNet(name) || (name.Contains('\\') && IsDotNet(name.Replace("\\", string.Empty, StringComparison.Ordinal)));

    private static bool Strays(string name, string? cwd)
    {
        if (!ShellWord.IsReadable(name))
            return true;

        return IsSourceName(name) && !(LiteralPath(cwd, name) is { } path && Untreed(path));
    }
}
