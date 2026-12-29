namespace TerseSharp.Core;

internal static class WorkspaceHint
{
    public const int Worktree = 3;
    public const int Suffix = 6;
    private const int Folder = 4;
    private const int Checkout = 5;

    public static int Matched(LoadedWorkspace workspace, string hint) =>
        Matched(workspace.SolutionPath, workspace.Root, workspace.Git, hint);

    public static int Matched(string solutionPath, string root, GitContext git, string hint)
    {
        var tier = Matched(solutionPath, root, git.WorktreeName, hint);

        return tier is int.MaxValue && git.Root is { } checkout && SameFolder(checkout, hint) ? Checkout : tier;
    }

    public static int Matched(string solutionPath, string root, string worktreeName, string hint) =>
        Written(solutionPath, root, worktreeName, Path.TrimEndingDirectorySeparator(hint));

    private static int Written(string solutionPath, string root, string worktreeName, string hint) => hint switch
    {
        _ when Path.IsPathRooted(hint) && PathBoundary.SameFile(solutionPath, Path.GetFullPath(hint)) => 0,
        _ when Same(Path.GetFileName(solutionPath), hint) => 1,
        _ when Same(Path.GetFileNameWithoutExtension(solutionPath), hint) => 2,
        _ when Same(worktreeName, hint) => Worktree,
        _ when Same(Path.GetFileName(root), hint) || SameFolder(root, hint) => Folder,
        _ when EndsWith(solutionPath, hint) || EndsWith(root, hint) => Suffix,
        _ => int.MaxValue,
    };

    public static bool Same(string left, string right) => left.Equals(right, StringComparison.OrdinalIgnoreCase);

    private static bool SameFolder(string folder, string hint) =>
        Path.IsPathRooted(hint)
        && PathBoundary.SameFile(Path.TrimEndingDirectorySeparator(folder), Path.TrimEndingDirectorySeparator(Path.GetFullPath(hint)));

    private static bool EndsWith(string path, string hint) =>
        hint.Length > 0
        && !Path.IsPathRooted(hint)
        && path.EndsWith(Path.DirectorySeparatorChar + hint.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar), PathBoundary.Comparison);
}
