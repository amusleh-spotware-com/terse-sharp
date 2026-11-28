namespace TerseSharp.Core;

public static class DiagnosticPathScope
{
    public static string? Hint(string? path) =>
        path is ['{', .., '}'] ? path[1..path.AsSpan().IndexOfAny(',', '}')] : path;

    internal static bool Selects(string root, string path) =>
        path.AsSpan().IndexOfAny('*', '?', '{') >= 0 || Directory.Exists(Resolve(root, path));

    internal static IEnumerable<string> Selected(LoadedWorkspace workspace, string path)
    {
        foreach (var id in DocumentScope.Select(workspace, Widened(workspace.Root, path), false))
        {
            if (workspace.Solution.GetDocument(id)?.FilePath is { } file)
                yield return file;
        }
    }

    private static string Widened(string root, string path) =>
        path is ['{', .., '}'] && path.AsSpan(1, path.Length - 2).IndexOfAny('{', '}') < 0
            ? string.Concat("{", string.Join(',', path[1..^1].Split(',').Select(entry => WidenedEntry(root, entry))), "}")
            : WidenedEntry(root, path);

    private static string WidenedEntry(string root, string entry) =>
        Directory.Exists(Resolve(root, entry)) ? entry.TrimEnd('/', '\\') + "/**/*" : entry;

    private static string Resolve(string root, string path) =>
        Path.IsPathRooted(path) ? Path.GetFullPath(path) : Path.GetFullPath(Path.Combine(root, path));
}
