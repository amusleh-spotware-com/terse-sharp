using System.Collections.Frozen;

namespace TerseSharp.Server;

public static class StaleRun
{
    private const int MaxNamed = 3;

    public static string Annotated(string verdict, int before, int after, IReadOnlyList<string>? roots = null, FrozenSet<string>? outside = null) =>
        Note(before, after, roots, outside) is { } note ? verdict + "\n" + note : verdict;

    public static string? Note(int before, int after, IReadOnlyList<string>? roots = null, FrozenSet<string>? outside = null)
    {
        var written = EditPulse.Written(before, after);
        string[] inside = [.. written.Where(path => Inside(path, roots))];
        string[] built = [.. inside.Where(path => outside?.Contains(path) is not true)];
        var stale = after - before - (written.Count - built.Length);

        return stale > 0
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"STALE {stale} document(s) changed after this run started{Named(built, roots)}{Elsewhere(inside.Length - built.Length)} - this verdict describes the tree as it was when the run began, not as it is now; re-run it")
            : null;
    }

    private static string Elsewhere(int documents) => documents is 0
        ? string.Empty
        : string.Create(CultureInfo.InvariantCulture, $", {documents} outside this run's projects");

    private static string Named(string[] built, IReadOnlyList<string>? roots)
    {
        string[] paths =
        [
            .. built
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MaxNamed)
                .Select(path => Relative(path, roots)),
        ];

        return paths.Length is 0 ? string.Empty : " (" + string.Join(", ", paths) + ")";
    }

    private static bool Inside(string path, IReadOnlyList<string>? roots) =>
        roots is not { Count: > 0 } || roots.Any(root => PathBoundary.Contains(root, path) && !WorkspaceFiles.IsExcluded(path, root));

    private static string Relative(string path, IReadOnlyList<string>? roots)
    {
        foreach (var root in roots ?? [])
        {
            if (PathBoundary.Contains(root, path))
                return PositionFormat.Relative(root, path);
        }

        return path;
    }
}
