using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct OmittedPaths(string[] Paths, bool Unchecked);

internal static class OmittedCandidates
{
    public static async Task<OmittedPaths> OfAsync(OmittedScope scope, CancellationToken cancellationToken)
    {
        Project[] projects =
        [
            .. scope.Reach.Documents
                .Select(static document => document.Project)
                .Where(static project => project.FilePath is { Length: > 0 })
                .DistinctBy(static project => project.FilePath, PathBoundary.Comparer),
        ];
        var found = Beneath(scope, [.. projects.Select(static project => project.FilePath).OfType<string>()]);

        var linked = await LinkedAsync(projects, scope.Workspace.Load.Axes, cancellationToken).ConfigureAwait(false);

        found.UnionWith(linked.Paths.Where(path => IsOmitted(scope, path)));

        var generators = Generators(scope.Workspace.Solution);

        return linked with { Paths = [.. found.Where(path => !IsEmitted(path, generators))] };
    }

    private static async Task<OmittedPaths> LinkedAsync(Project[] projects, LoadAxes axes, CancellationToken cancellationToken)
    {
        List<string> sources = [];
        List<Project> open = [];

        foreach (var project in projects)
        {
            var linked = await LinkedSources.OfAsync(project.FilePath ?? string.Empty, cancellationToken).ConfigureAwait(false);

            sources.AddRange(linked.Sources);

            if (Array.Exists(linked.Open, written => !IsLoaded(project, written)))
                open.Add(project);
        }

        var evaluated = await ConfigurationBuilds.LinkedAsync(open, axes, cancellationToken).ConfigureAwait(false);

        return new([.. sources, .. evaluated ?? []], evaluated is null);
    }

    private static bool IsLoaded(Project project, string written)
    {
        var file = written[(written.AsSpan().LastIndexOfAny('/', '\\', ')') + 1)..];
        var directory = Path.GetDirectoryName(project.FilePath) ?? string.Empty;

        return project.Documents
            .Select(static document => document.FilePath)
            .OfType<string>()
            .Any(path => string.Equals(Path.GetFileName(path), file, PathBoundary.Comparison) && !PathBoundary.Contains(directory, path));
    }

    private static HashSet<string> Beneath(OmittedScope scope, string[] projects)
    {
        var files = scope.Workspace.Indexes.Paths().Paths;
        var folders = Folders(files);
        var searched = projects.Select(static project => Path.GetDirectoryName(project)).OfType<string>().ToHashSet(PathBoundary.Comparer);
        HashSet<string> found = [with(PathBoundary.Comparer)];

        foreach (var file in files)
        {
            if (IsOmitted(scope, file.FullPath) && Owner(file.FullPath, folders) is { } owner && searched.Contains(owner))
                found.Add(file.FullPath);
        }

        return found;
    }

    private static HashSet<string> Folders(ReadOnlySpan<WorkspacePath> files)
    {
        HashSet<string> folders = [with(PathBoundary.Comparer)];

        foreach (var file in files)
        {
            if (SolutionFile.IsProjectFile(file.FullPath) && Path.GetDirectoryName(file.FullPath) is { } folder)
                folders.Add(folder);
        }

        return folders;
    }

    private static string? Owner(string file, HashSet<string> folders)
    {
        var folder = Path.GetDirectoryName(file);

        while (folder is not null && !folders.Contains(folder))
            folder = Path.GetDirectoryName(folder);

        return folder;
    }

    private static bool IsOmitted(OmittedScope scope, string path) =>
        IsSource(scope, path)
        && scope.Workspace.Solution.GetDocumentIdsWithFilePath(path).IsEmpty
        && scope.Edited.GetDocumentIdsWithFilePath(path).IsEmpty;

    private static bool IsSource(OmittedScope scope, string path) =>
        path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
        && path.StartsWith(scope.Reach.Under ?? string.Empty, PathBoundary.Comparison)
        && !GeneratedCode.IsBuildOutput(scope.Workspace.Root, path);

    private static HashSet<string> Generators(Solution solution) => solution.Projects
        .SelectMany(static project => project.AnalyzerReferences)
        .Select(static reference => Path.GetFileNameWithoutExtension(reference.FullPath))
        .OfType<string>()
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static bool IsEmitted(string path, HashSet<string> generators) =>
        GeneratedCode.IsGeneratedName(path)
        && Path.GetDirectoryName(Path.GetDirectoryName(path)) is { } folder
        && generators.Contains(Path.GetFileName(folder));
}
