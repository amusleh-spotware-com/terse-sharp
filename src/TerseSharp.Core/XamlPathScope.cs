namespace TerseSharp.Core;

internal static class XamlPathScope
{
    public static IEnumerable<XamlFileRecord> Filter(string root, IEnumerable<XamlFileRecord> files, string? path)
    {
        if (path is not { Length: > 0 })
            return files;

        var glob = FileGlob.Compile(Pattern(root, path));

        return files.Where(file => glob.MatchesRelative(file.Relative));
    }

    public static TerseError NoMatch(string path) => Errors.Invalid(
        string.Create(CultureInfo.InvariantCulture, $"path '{path}' matches no XAML file of the workspace"),
        "pass a .xaml file, a directory or a glob such as **/Views/*.xaml, or drop path= to search every XAML file");

    private static string Pattern(string root, string path)
    {
        if (path.AsSpan().IndexOfAny('*', '?', '{') >= 0)
            return path;

        var relative = (Path.IsPathRooted(path) ? Path.GetRelativePath(root, path) : path).Replace('\\', '/').TrimEnd('/');

        return Directory.Exists(Path.Combine(root, relative)) ? relative + "/**" : relative;
    }
}
