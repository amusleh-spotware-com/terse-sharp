using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed class RestoreMemo(string root, WorkspaceSync sync)
{
    private Seen? seen;

    public string[] Unrestored(Solution solution)
    {
        var stirred = sync.Stirred;

        if (Volatile.Read(ref seen) is { } held && IsWatching && held.Answers(solution, stirred))
            return UnrestoredProjects.Find(held.Unproven.Select(solution.GetProject).OfType<Project>());

        Project[] unproven = [.. solution.Projects.Where(project => !IsRestoredUnderRoot(project))];

        Volatile.Write(ref seen, new(new(solution), stirred, Array.ConvertAll(unproven, static project => project.Id)));

        return UnrestoredProjects.Find(unproven);
    }

    private bool IsWatching => sync is { State: WatchState.Active, Reloading: false };

    private bool IsRestoredUnderRoot(Project project) =>
        project.FilePath is { Length: > 0 } path && PathBoundary.Contains(root, path) && UnrestoredProjects.IsRestoredInPlace(project);

    private sealed record Seen(WeakReference<Solution> Source, int Stirred, ProjectId[] Unproven)
    {
        public bool Answers(Solution asked, int stirred) =>
            Stirred == stirred && Source.TryGetTarget(out var held) && ReferenceEquals(held, asked);
    }
}
