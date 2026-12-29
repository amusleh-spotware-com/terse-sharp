namespace TerseSharp.Server;

internal readonly record struct GuardSite(string? Here, string? Origin)
{
    public bool Entered => !string.Equals(Full(Here), Full(Origin), PathBoundary.Comparison);

    private string? Home => ToolGuard.TreeRoot(Origin);

    public bool Foreign => Entered && !(Home is { } home && PathBoundary.Contains(home, Full(Here)));

    public string Folder => Full(Here);

    public string Root => Foreign ? " root=\"" + Slashed(Full(Here)) + "\"" : string.Empty;

    public string Loaded => Foreign ? "load_workspace path=\"" + Slashed(ToolGuard.TreeRoot(Here) ?? Full(Here)) + "\"  then  " : string.Empty;

    public string Read(string path) => Entered ? Placed(path) : path;

    public string Write(string path) => Entered ? Placed(path) : ToolGuard.TreeRelative(path, Here);

    public string Glob(string glob) => Entered && !Foreign ? Placed(glob) : glob;

    private string Placed(string path)
    {
        if (path is [] or ['~' or '$' or '<' or '/', ..] || Path.IsPathRooted(path))
            return path;

        var full = Path.GetFullPath(Path.Combine(Full(Here), path));

        return Slashed(Home is { } home && PathBoundary.Contains(home, full) ? Path.GetRelativePath(home, full) : full);
    }

    private static string Full(string? directory) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory is { Length: > 0 } ? directory : Environment.CurrentDirectory));

    private static string Slashed(string path) => path.Replace('\\', '/');
}
