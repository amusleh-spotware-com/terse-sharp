using System.Collections.Concurrent;
using System.Collections.Frozen;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public readonly record struct BuildWatch(WorkspaceSync Sync, int Disturbances)
{
    public static BuildWatch Over(LoadedWorkspace workspace) => new(workspace.Sync, workspace.Sync.Disturbances);

    public bool Undisturbed => Sync.State is WatchState.Active && Sync.Disturbances == Disturbances;
}

public static class GreenBuilds
{
    private static readonly ConcurrentDictionary<string, GreenBuild> Latest = new(PathBoundary.Comparer);

    public static void Settled(string root, IReadOnlyList<string> compiledOutputs, BuildWatch watch)
    {
        if (compiledOutputs.Count > 0 && watch.Undisturbed)
            Latest[root] = new GreenBuild(compiledOutputs.Select(Path.GetFullPath).ToFrozenSet(PathBoundary.Comparer), watch);
        else
            Latest.TryRemove(root, out _);
    }

    public static IReadOnlySet<string> Phantoms(string root, Solution solution, IReadOnlyDictionary<string, int> baseline) =>
        baseline.Count > 0 && Latest.TryGetValue(root, out var build) && build.Watch.Undisturbed
            ? baseline.Keys.Where(key => Compiled(root, solution, build.Outputs, key)).ToFrozenSet(StringComparer.Ordinal)
            : [];

    private static bool Compiled(string root, Solution solution, FrozenSet<string> outputs, string key)
    {
        if (ErrorSites.FileOf(key) is not { } file)
            return false;

        var documents = solution.GetDocumentIdsWithFilePath(Path.GetFullPath(file, root));

        return !documents.IsEmpty && documents.All(document => solution.GetProject(document.ProjectId)?.OutputFilePath is { } output && outputs.Contains(output));
    }

    private sealed record GreenBuild(FrozenSet<string> Outputs, BuildWatch Watch);
}
