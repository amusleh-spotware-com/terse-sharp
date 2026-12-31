using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class StampSweep
{
    public const int DocumentLimit = 2_000;

    public static int Limit(string root) => JournalSupport.IsAvailable && VolumeJournal.Of(root) is not null && new FolderWatch().Covers(Path.Join(root, "any")) ? int.MaxValue : DocumentLimit;

    public static IReadOnlyCollection<string> Documents(Solution solution, string root, int limit)
    {
        HashSet<string> paths = [with(StringComparer.OrdinalIgnoreCase)];

        foreach (var project in solution.Projects)
        {
            Collect(project, root, paths, limit);

            if (paths.Count > limit)
                return [];
        }

        return paths;
    }

    public static bool Moved(string path, FileStamp known) =>
        known != FileStamp.Missing && Written(path) is { } ticks && ticks != known.Ticks;

    public static bool Tracked(string path, string root) =>
        !WorkspaceFiles.IsTemporary(path) && !WorkspaceFiles.IsExcluded(path, root);

    private static void Collect(Project project, string root, HashSet<string> paths, int limit)
    {
        foreach (var document in project.Documents)
        {
            if (document.FilePath is { Length: > 0 } path && Tracked(path, root) && paths.Add(path) && paths.Count > limit)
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
