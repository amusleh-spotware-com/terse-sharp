namespace TerseSharp.Server;

internal static class InstalledVersion
{
    private const string StoreFolder = ".store";

    public static string? Notice() => Notice(AppContext.BaseDirectory, UpdateSettings.Version());

    internal static string? Notice(string baseDirectory, string running)
    {
        if (!ReleaseVersion.TryParse(running, out var current) || Package(baseDirectory) is not { } package)
            return null;

        var newest = Newest(package);

        return newest is { } installed && installed.IsNewerThan(current)
            ? string.Create(CultureInfo.InvariantCulture, $"NOTE terse {installed} is installed; this server is {current} - reconnect with /mcp to use it")
            : null;
    }

    internal static DirectoryInfo? Package(string baseDirectory)
    {
        for (var directory = new DirectoryInfo(baseDirectory); directory.Parent is { } parent; directory = parent)
        {
            if (parent.Name.Equals(StoreFolder, StringComparison.OrdinalIgnoreCase))
                return directory;
        }

        return null;
    }

    private static ReleaseVersion? Newest(DirectoryInfo package)
    {
        ReleaseVersion? newest = null;

        foreach (var directory in package.Exists ? package.EnumerateDirectories() : [])
        {
            if (ReleaseVersion.TryParse(directory.Name, out var version) && !(newest is { } best && best.IsNewerThan(version)))
                newest = version;
        }

        return newest;
    }
}
