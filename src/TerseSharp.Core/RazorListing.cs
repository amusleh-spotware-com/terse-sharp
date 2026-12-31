namespace TerseSharp.Core;

internal static class RazorListing
{
    public static string[] Of(PathIndex paths)
    {
        List<string> found = [];

        foreach (var path in paths.Paths)
        {
            if (RazorDocument.IsRazor(path.FullPath) && !RazorFiles.IsGenerated(path.FullPath))
                found.Add(path.FullPath);
        }

        return found.Count < 2 ? [.. found] : InWalkingOrder(found);
    }

    private static string[] InWalkingOrder(List<string> found)
    {
        Folder[] folders = [.. found.GroupBy(static file => Path.GetDirectoryName(file) ?? string.Empty, StringComparer.Ordinal).Select(static (files, index) => new Folder(files.Key, index, [.. files]))];

        Array.Sort(folders, static (left, right) => Order(left, right));

        return [.. folders.SelectMany(static folder => folder.Files)];
    }

    private static int Order(Folder left, Folder right) => (left.Seen == right.Seen, Holds(left, right), Holds(right, left)) switch
    {
        (true, _, _) => 0,
        (_, true, _) => -1,
        (_, _, true) => 1,
        _ => right.Seen.CompareTo(left.Seen),
    };

    private static bool Holds(Folder outer, Folder inner) =>
        inner.Path.Length > outer.Path.Length
        && inner.Path.StartsWith(outer.Path, StringComparison.Ordinal)
        && (Path.EndsInDirectorySeparator(outer.Path) || inner.Path[outer.Path.Length] == Path.DirectorySeparatorChar);

    private readonly record struct Folder(string Path, int Seen, string[] Files);
}
