using System.Buffers;

namespace TerseSharp.Core;

internal static class RootedPath
{
    private static readonly SearchValues<string> Unresolved = SearchValues.Create(["..", "/./", "\\.\\", "//", "\\\\"], StringComparison.Ordinal);

    public static ReadOnlySpan<char> Relative(string root, string file) => IsDirectlyUnder(root, file)
        ? file.AsSpan(root.Length + 1)
        : Path.GetRelativePath(root, file);

    private static bool IsDirectlyUnder(string root, string file) =>
        file.Length > root.Length + 1
        && !Path.EndsInDirectorySeparator(root)
        && file[root.Length] is var separator && (separator == Path.DirectorySeparatorChar || separator == Path.AltDirectorySeparatorChar)
        && file.StartsWith(root, PathBoundary.Comparison)
        && !file.AsSpan(root.Length + 1).ContainsAny(Unresolved);
}
