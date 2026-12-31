using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MSBuild;

namespace TerseSharp.Core;

internal static class WorkspaceLoader
{
    public static async Task<LoadedWorkspace> LoadAsync(string path, WorkspaceSeed seed, CancellationToken cancellationToken)
    {
        MsBuildBootstrap.Ensure();

        var warmed = seed.Watch ? WatcherWarmup.OnceAsync() : Task.CompletedTask;

        var full = Path.GetFullPath(path);
        var reported = new ConcurrentQueue<WorkspaceDiagnostic>();
        var workspace = MSBuildWorkspace.Create(seed.Axes.Properties());

        workspace.SkipUnrecognizedProjects = true;
        workspace.RegisterWorkspaceFailedHandler(args => reported.Enqueue(args.Diagnostic));

        var stopwatch = Stopwatch.StartNew();
        var started = DateTime.UtcNow;
        var solution = await OpenAsync(workspace, full, cancellationToken).ConfigureAwait(false);

        stopwatch.Stop();

        var mapping = seed.Axes.Configuration is { Length: > 0 }
            ? ConfigurationMapping.MappingCheck.None
            : await ConfigurationMapping.MismatchesAsync(full, cancellationToken).ConfigureAwait(false);
        var result = Describe(full, solution, stopwatch.ElapsedMilliseconds, reported, seed.Axes) with { ConfigurationMismatches = mapping.Warnings, SeverityRemaps = mapping.Remaps };

        var loaded = new LoadedWorkspace(workspace, result, GitContext.Detect(full), seed);
        string[] inputs = [.. WorkspaceSync.InputsOf(solution, loaded.Root)];
        loaded.Sync.Feed(inputs);
        loaded.Sync.Baseline([.. Loaded(solution), .. inputs, .. StampSweep.Documents(solution, loaded.Root, StampSweep.Limit(loaded.Root))], started);
        await warmed.ConfigureAwait(false);

        return loaded;
    }

    private static async Task<Solution> OpenAsync(
        MSBuildWorkspace workspace,
        string path,
        CancellationToken cancellationToken)
    {
        if (WorkspaceDiscovery.IsSolution(path))
            return await workspace.OpenSolutionAsync(path, cancellationToken: cancellationToken).ConfigureAwait(false);

        var project = await workspace.OpenProjectAsync(path, cancellationToken: cancellationToken).ConfigureAwait(false);

        return project.Solution;
    }

    private static WorkspaceLoadResult Describe(
        string path,
        Solution solution,
        long elapsedMilliseconds,
        IReadOnlyCollection<WorkspaceDiagnostic> reported,
        LoadAxes axes)
    {
        var loaded = Loaded(solution).GetAlternateLookup<ReadOnlySpan<char>>();
        var stopped = Messages(reported, loaded, stopped: true);
        var empty = EmptyProjectLoad.Failures(solution);

        return new(
            path,
            solution.Projects.Count(),
            solution.Projects.Sum(project => project.Documents.Count()),
            elapsedMilliseconds,
            empty.Length is 0 ? stopped : [.. stopped, .. empty],
            Messages(reported, loaded, stopped: false),
            axes.TargetFramework,
            AnalyzerRebind.Unresolved(solution),
            RestoreMissing: UnrestoredProjects.Find(solution),
            Configuration: axes.Configuration);
    }

    private static string[] Messages(
        IReadOnlyCollection<WorkspaceDiagnostic> reported,
        HashSet<string>.AlternateLookup<ReadOnlySpan<char>> loaded,
        bool stopped) =>
        [.. reported
            .Where(diagnostic => StoppedALoad(diagnostic, loaded) == stopped)
            .Select(diagnostic => diagnostic.Message)
            .Distinct(StringComparer.Ordinal)
            .Take(20)];

    private static HashSet<string> Loaded(Solution solution)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var project in solution.Projects)
        {
            if (project.FilePath is { Length: > 0 } path)
                paths.Add(path);
        }

        return paths;
    }

    private static bool StoppedALoad(WorkspaceDiagnostic diagnostic, HashSet<string>.AlternateLookup<ReadOnlySpan<char>> loaded) =>
        diagnostic.Kind is WorkspaceDiagnosticKind.Failure
        && !loaded.Contains(LoadFailureSummary.ProjectPathOf(diagnostic.Message));
}
