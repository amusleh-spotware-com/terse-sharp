namespace TerseSharp.Core;

internal sealed class ProjectFolders
{
    private const string Ending = "proj";

    private readonly string root;
    private readonly Dictionary<string, string> projects = [with(PathBoundary.Comparer)];

    public ProjectFolders(string root, PathIndex index)
    {
        this.root = Path.TrimEndingDirectorySeparator(root);

        foreach (ref readonly var path in index.Paths)
        {
            if (IsProject(Path.GetFileName(path.FullPath.AsSpan())))
                projects.TryAdd(Path.GetDirectoryName(path.FullPath) ?? string.Empty, path.FullPath);
        }
    }

    public string? Nearest(string? directory)
    {
        for (var current = directory; current is { Length: > 0 }; current = Path.GetDirectoryName(current))
        {
            if (projects.TryGetValue(current, out var project))
                return project;

            if (PathBoundary.Comparer.Equals(current, root))
                return ResxProject.Nearest(Path.GetDirectoryName(current));
        }

        return null;
    }

    private static bool IsProject(ReadOnlySpan<char> name) =>
        name.EndsWith(Ending, StringComparison.OrdinalIgnoreCase) && name[..^Ending.Length].Contains('.');
}
