namespace TerseSharp.Server;

internal static class BuildHostCommand
{
    public const string Host = "Microsoft.CodeAnalysis.Workspaces.MSBuild.BuildHost";
    private const int PipeNameLength = 36;

    private static readonly string CoreHost = Path.Join("BuildHost-netcore", Host + ".dll");
    private static readonly string FrameworkHost = Path.Join("BuildHost-net472", Host + ".exe");

    public static bool IsOwn(ReadOnlySpan<char> command, string directory) =>
        LaunchesFrom(command, directory)
        || (InstalledVersion.Package(directory) is { FullName: var package } && LaunchesAnyVersion(command, package));

    private static bool LaunchesFrom(ReadOnlySpan<char> command, string directory) =>
        Launches(command, Path.Join(directory, CoreHost)) || Launches(command, Path.Join(directory, FrameworkHost));

    private static bool LaunchesAnyVersion(ReadOnlySpan<char> command, string package) =>
        LaunchesBelow(command, package, CoreHost) || LaunchesBelow(command, package, FrameworkHost);

    private static bool Launches(ReadOnlySpan<char> command, ReadOnlySpan<char> host)
    {
        var at = command.IndexOf(host, StringComparison.OrdinalIgnoreCase);

        return at >= 0 && NamesAPipe(command[(at + host.Length)..]);
    }

    private static bool LaunchesBelow(ReadOnlySpan<char> command, ReadOnlySpan<char> package, ReadOnlySpan<char> host)
    {
        var at = command.IndexOf(package, StringComparison.OrdinalIgnoreCase);

        if (at < 0)
            return false;

        var below = command[(at + package.Length)..];
        var end = below.IndexOf(host, StringComparison.OrdinalIgnoreCase);

        return end > 0 && IsFolderBelow(below[..end]) && NamesAPipe(below[(end + host.Length)..]);
    }

    private static bool IsFolderBelow(ReadOnlySpan<char> path) =>
        path[0] == Path.DirectorySeparatorChar && Path.EndsInDirectorySeparator(path) && IsPlain(path);

    private static bool IsPlain(ReadOnlySpan<char> path) =>
        !path.Contains('"') && !path.Contains("..", StringComparison.Ordinal);

    private static bool NamesAPipe(ReadOnlySpan<char> arguments)
    {
        var pipe = arguments.TrimStart("\" ");

        return pipe.Length >= PipeNameLength && Guid.TryParseExact(pipe[..PipeNameLength], "D", out _);
    }
}
