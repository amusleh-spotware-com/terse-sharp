namespace TerseSharp.Core;

internal readonly record struct WorkspaceIdentity(string SolutionPath, string Root, GitContext Git, LoadAxes Axes, bool Evicted = false)
{
    public static WorkspaceIdentity From(LoadedWorkspace workspace) =>
        new(workspace.SolutionPath, workspace.Root, workspace.Git, workspace.Load.Axes);

    public static WorkspaceIdentity[] Closest(WorkspaceIdentity[] known, string hint)
    {
        var tiers = Array.ConvertAll(known, candidate => candidate.Tier(hint));
        var best = tiers.DefaultIfEmpty(int.MaxValue).Min();

        return best is int.MaxValue ? [] : [.. known.Where((_, index) => tiers[index] == best)];
    }

    public static WorkspaceIdentity? AtCheckoutRoot(WorkspaceIdentity[] tied, string hint) =>
        WorkspaceRegistry.OneCheckout(Array.ConvertAll(tied, candidate => candidate.Git))
        && Array.TrueForAll(tied, candidate => candidate.Matched(hint) is WorkspaceHint.Worktree)
        && Array.FindAll(tied, candidate => WorkspaceRegistry.SitsAtWorktreeRoot(candidate.Root, candidate.Git)) is [var rooted]
            ? rooted
            : null;

    private int Matched(string hint) => WorkspaceHint.Matched(SolutionPath, Root, Git, hint);

    private int Tier(string hint) => WorkspaceRegistry.Ranked(Matched(hint), Git.WorktreeName, hint);
}
