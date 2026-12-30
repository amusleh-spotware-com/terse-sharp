using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class StampSweep
{
    public const int DocumentLimit = 2_000;
    private const int ParallelFrom = 64;

    public static IReadOnlyCollection<string> Documents(Solution solution, string root)
    {
        HashSet<string> paths = [with(StringComparer.OrdinalIgnoreCase)];

        foreach (var project in solution.Projects)
        {
            Collect(project, root, paths);

            if (paths.Count > DocumentLimit)
                return [];
        }

        return paths;
    }

    public static IEnumerable<string> Changed(ConcurrentDictionary<string, FileStamp> recorded, string root)
    {
        var entries = recorded.ToArray();

        return entries.Length < ParallelFrom
            ? entries.Where(entry => Changed(entry, root)).Select(static entry => entry.Key)
            : entries.AsParallel().Where(entry => Changed(entry, root)).Select(static entry => entry.Key).ToArray();
    }

    private static bool Changed(KeyValuePair<string, FileStamp> entry, string root) =>
        Moved(entry.Key, entry.Value) && Tracked(entry.Key, root);

    public static bool Moved(string path, FileStamp known) =>
        known != FileStamp.Missing && Written(path) is { } ticks && ticks != known.Ticks;

    public static bool Tracked(string path, string root) =>
        !WorkspaceFiles.IsTemporary(path) && !WorkspaceFiles.IsExcluded(path, root);

    private static void Collect(Project project, string root, HashSet<string> paths)
    {
        foreach (var document in project.Documents)
        {
            if (document.FilePath is { Length: > 0 } path && Tracked(path, root) && paths.Add(path) && paths.Count > DocumentLimit)
                return;
        }
    }

    private static long? Written(string path)
    {
        try
        {
            return File.GetLastWriteTimeUtc(path).Ticks;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
