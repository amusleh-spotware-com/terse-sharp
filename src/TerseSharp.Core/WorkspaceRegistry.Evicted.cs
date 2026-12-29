namespace TerseSharp.Core;

public sealed partial class WorkspaceRegistry
{
    public string WorkingDirectory { get; init; } = Environment.CurrentDirectory;

    public string? Evicted(string? hint)
    {
        if (string.IsNullOrWhiteSpace(hint))
            return null;

        lock (map)
            return Meant(hint) is { Evicted: true } gone && File.Exists(gone.SolutionPath) ? gone.SolutionPath : null;
    }

    public async Task<string?> RestoredAsync(string solutionPath, CancellationToken cancellationToken)
    {
        if (evictions.Recalled(solutionPath)?.Identity is not { } gone)
            return null;

        var load = await LoadAsync(gone.SolutionPath, gone.Axes, cancellationToken).ConfigureAwait(false);

        return load.Eviction is { } eviction ? Restored(load, eviction) : null;
    }

    public string? Owner(string? hint, string root)
    {
        var name = string.IsNullOrWhiteSpace(hint) ? null : hint;

        lock (map)
        {
            var candidates = name is null ? Known() : WorkspaceIdentity.Closest(Known(), name);
            var holders = Array.FindAll(candidates, candidate => PathBoundary.SameFile(candidate.Root, root));

            return (name, candidates.Length, holders) switch
            {
                ({ } alias, _, _) when aliases.ContainsKey(alias) => null,
                (not null, < 2, _) => null,
                (_, _, [var only]) => only.SolutionPath,
                (null, _, []) => root,
                _ => null,
            };
        }
    }

    internal int Closeness(string root)
    {
        var real = PathBoundary.RealDirectory(root);
        var working = PathBoundary.RealDirectory(WorkingDirectory);

        return (PathBoundary.Contains(real, working), PathBoundary.Contains(working, real)) switch
        {
            (true, _) => 2,
            (_, true) => 1,
            _ => 0,
        };
    }

    private static string Restored(WorkspaceLoadResult load, WorkspaceEviction eviction) => string.Concat(
        "workspace=" + Path.GetFileName(load.SolutionPath) + " was loaded again - ",
        eviction.Describe(DateTimeOffset.UtcNow),
        load.Displaced is { } displaced ? "; " + displaced : string.Empty);

    private string? Outgoing(string kept) => workspaces
        .Where(entry => !entry.Key.Equals(kept, StringComparison.OrdinalIgnoreCase))
        .OrderBy(entry => Closeness(entry.Value.Root))
        .ThenBy(entry => entry.Value.LastUsedUtc)
        .Select(entry => entry.Key)
        .FirstOrDefault();

    private WorkspaceIdentity[] Known() => [.. workspaces.Values.Select(WorkspaceIdentity.From), .. evictions.Identities()];

    private WorkspaceIdentity? Meant(string hint)
    {
        var known = Known();
        var meant = aliases.TryGetValue(hint, out var full)
            ? Array.FindAll(known, candidate => WorkspaceHint.Same(candidate.SolutionPath, full))
            : WorkspaceIdentity.Closest(known, hint);

        return meant is [var only] ? only : WorkspaceIdentity.AtCheckoutRoot(meant, hint);
    }

    private string[] Rivals(string hint)
    {
        var closest = WorkspaceIdentity.Closest(Known(), hint);

        return WorkspaceIdentity.AtCheckoutRoot(closest, hint) is { Evicted: false }
            ? []
            : [.. closest.Where(static candidate => candidate.Evicted && File.Exists(candidate.SolutionPath)).Select(static gone => Path.GetFileName(gone.SolutionPath) + " (evicted) -> " + gone.SolutionPath)];
    }

    private TerseError Missing(LoadedWorkspace[] loaded, string hint) => Errors.WorkspaceNotFound(
        hint,
        Names(loaded),
        [.. WorkspaceIdentity.Closest(evictions.Identities(), hint).Select(gone => gone.SolutionPath).Where(File.Exists).Concat(Suggested(loaded, hint)).Distinct(PathBoundary.Comparer)]);
}
