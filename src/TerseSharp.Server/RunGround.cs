namespace TerseSharp.Server;

public readonly record struct RunGround(string Root, IReadOnlyList<string> Nested)
{
    private const string LinkedFolder = "worktrees";

    public IReadOnlyList<string> Outside { get; init; } = [];

    public static RunGround Around(LoadedWorkspace ran, IReadOnlyList<LoadedWorkspace> loaded) =>
        Between(new(ran.Root, ran.Git), loaded.Select(static other => new Checkout(other.Root, other.Git))) with { Outside = ran.FoldersOutsideTheRoot };

    public bool Covers(string path) =>
        Outside.Prepend(Root).Any(folder => Holds(folder, path)) && !Nested.Any(nested => PathBoundary.Contains(nested, path));

    public string Relative(string path) => PathBoundary.Contains(Root, path) ? PositionFormat.Relative(Root, path) : path;

    private static bool Holds(string folder, string path) => PathBoundary.Contains(folder, path) && !WorkspaceFiles.IsExcluded(path, folder);

    internal static RunGround Between(Checkout ran, IEnumerable<Checkout> loaded) =>
        new(ran.Root, [.. loaded.Where(other => PathBoundary.Contains(ran.Root, other.Root) && IsOtherWorktree(ran.Git, other.Git)).Select(static other => other.Root)]);

    private static bool IsOtherWorktree(GitContext ran, GitContext other) =>
        !PathBoundary.Comparer.Equals(ran.Root, other.Root) && IsLinked(other.HeadPath);

    private static bool IsLinked(ReadOnlySpan<char> headPath) =>
        Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(headPath))).Equals(LinkedFolder, StringComparison.OrdinalIgnoreCase);

    internal readonly record struct Checkout(string Root, GitContext Git);
}
