namespace TerseSharp.Server;

internal static class ScratchFolder
{
    private static readonly string[] Variables = ["TMPDIR", "TEMP", "TMP"];
    private static readonly string[] Shared = ["/tmp", "/private/tmp"];

    public static bool Holds(string? folder, string? session)
    {
        if (folder is not { Length: > 0 } || session is null || folder.Contains('\0'))
            return false;

        if (Array.Find(Roots(), root => PathBoundary.Contains(root, folder)) is not { } found)
            return false;

        return Top(session, found) is not { } own || !string.Equals(Top(folder, found), own, PathBoundary.Comparison);
    }

    private static string[] Roots()
    {
        var named = Array.ConvertAll(Variables, Environment.GetEnvironmentVariable).Append(Path.GetTempPath());
        var roots = OperatingSystem.IsWindows() ? named : named.Concat(Shared);

        return [.. roots.OfType<string>().Where(IsFolder).Select(Trimmed)];
    }

    private static bool IsFolder(string path) =>
        Path.IsPathFullyQualified(path) && !string.Equals(Trimmed(path), Path.GetPathRoot(Trimmed(path)), PathBoundary.Comparison);

    private static string Trimmed(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static string? Top(string folder, string root)
    {
        string? top = null;

        for (var directory = new DirectoryInfo(Trimmed(folder)); directory is not null && IsBelow(directory.FullName, root); directory = directory.Parent)
            top = ToolGuard.Marked(directory) is null ? top : directory.FullName;

        return top;
    }

    private static bool IsBelow(string folder, string root) =>
        PathBoundary.Contains(root, folder) && !string.Equals(folder, root, PathBoundary.Comparison);
}
