namespace TerseSharp.Server.Dashboard;

internal static class DashboardFolder
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public static string Root(string home) => Path.Join(home, ".terse", "dashboard");

    public static string Events(string home) => Path.Join(Root(home), "events");

    public static string Settings(string home) => Path.Join(Root(home), "settings.json");

    public static string Cleared(string home) => Path.Join(Root(home), "cleared");

    public static DirectoryInfo Created(string path) => OperatingSystem.IsWindows()
        ? Directory.CreateDirectory(path)
        : Directory.CreateDirectory(path, OwnerOnly);
}
