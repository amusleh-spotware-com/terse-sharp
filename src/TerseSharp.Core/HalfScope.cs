namespace TerseSharp.Core;

internal sealed class HalfScope(IEnumerable<string?> projects, IEnumerable<string?> tests, bool wantsTests)
{
    private readonly HashSet<string> projects = Directories(projects);
    private readonly HashSet<string> tests = Directories(tests);

    public bool Keeps(ReadOnlySpan<char> fullPath) => IsUnder(projects, fullPath) && IsUnder(tests, fullPath) == wantsTests;

    private static bool IsUnder(HashSet<string> directories, ReadOnlySpan<char> fullPath)
    {
        var known = directories.GetAlternateLookup<ReadOnlySpan<char>>();
        var rest = fullPath;

        while (rest.LastIndexOf(Path.DirectorySeparatorChar) is var end and > 0)
        {
            rest = rest[..end];

            if (known.Contains(rest))
                return true;
        }

        return false;
    }

    private static HashSet<string> Directories(IEnumerable<string?> files) => files
        .Select(Path.GetDirectoryName)
        .OfType<string>()
        .Select(static directory => Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)))
        .ToHashSet(PathBoundary.Comparer);
}
