using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct OmittedPaths(string[] Paths, bool Unchecked, string[] Unread);

internal static class OmittedCandidates
{
    public static async Task<OmittedPaths> OfAsync(OmittedScope scope, CancellationToken cancellationToken)
    {
        Project[] projects =
        [
            .. scope.Reach.Projects
                .Where(project => project.FilePath is { Length: > 0 } && Reached(project, scope.Reach.Under))
                .DistinctBy(static project => project.FilePath, PathBoundary.Comparer),
        ];
        var words = await scope.Workspace.Indexes.Words.OfAsync(scope.Workspace.Solution, cancellationToken).ConfigureAwait(false);
        var linked = await LinkedAsync(projects, scope, cancellationToken).ConfigureAwait(false);
        HashSet<string> found = [with(PathBoundary.Comparer), .. Beneath(scope, words, projects), .. linked.Paths.Where(path => IsOmitted(scope, path))];
        var generators = Generators(found.Any(static path => GeneratedCode.IsGeneratedName(path)) ? scope.Workspace.Solution.Projects : []);

        return linked with { Paths = [.. found.Where(path => !IsEmitted(path, generators))] };
    }

    private static bool Reached(Project project, string? under) => under is not { Length: > 0 } folder
        ? project.DocumentIds.Count > 0
        : project.Documents.Any(document => document.FilePath.AsSpan().StartsWith(folder, PathBoundary.Comparison));

    private static async Task<OmittedPaths> LinkedAsync(Project[] projects, OmittedScope scope, CancellationToken cancellationToken)
    {
        var memo = scope.Workspace.Indexes.Links.At(scope.Workspace.Sync);
        var links = new Dictionary<string, ProjectLinks>(memo, PathBoundary.Comparer);
        var asked = Array.FindAll(projects, project => !links.ContainsKey(project.FilePath ?? string.Empty));
        var read = await LinkedReads.OfAsync(asked, scope, cancellationToken).ConfigureAwait(false);

        foreach (var (project, found) in read.Found)
        {
            links[project] = found.Links;

            if (found.IsWatched)
                memo.TryAdd(project, found.Links);
        }

        ProjectLinks[] reached = [.. projects.Select(project => links[project.FilePath ?? string.Empty])];

        return new(
            [.. reached.SelectMany(static linked => linked.Sources)],
            read.IsUnchecked,
            [.. reached.SelectMany(static linked => linked.Unread).Distinct(PathBoundary.Comparer)]);
    }

    private static IEnumerable<string> Beneath(OmittedScope scope, SolutionWords words, Project[] projects)
    {
        var searched = projects.Select(static project => Path.GetDirectoryName(project.FilePath)).OfType<string>().ToHashSet(PathBoundary.Comparer);

        return scope.Workspace.Indexes.Omitted.Beneath(scope.Workspace, words)
            .Where(file => searched.Contains(file.Folder) && IsOmitted(scope, file.Path))
            .Select(static file => file.Path);
    }

    private static bool IsOmitted(OmittedScope scope, string path) =>
        IsSource(scope, path)
        && scope.Workspace.Solution.GetDocumentIdsWithFilePath(path).IsEmpty
        && scope.Edited.GetDocumentIdsWithFilePath(path).IsEmpty;

    private static bool IsSource(OmittedScope scope, string path) =>
        path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
        && path.StartsWith(scope.Reach.Under ?? string.Empty, PathBoundary.Comparison)
        && !GeneratedCode.IsBuildOutput(scope.Workspace.Root, path);

    private static HashSet<string> Generators(IEnumerable<Project> projects) => projects
        .SelectMany(static project => project.AnalyzerReferences)
        .Select(static reference => Path.GetFileNameWithoutExtension(reference.FullPath))
        .OfType<string>()
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static bool IsEmitted(string path, HashSet<string> generators) =>
        GeneratedCode.IsGeneratedName(path)
        && Path.GetDirectoryName(Path.GetDirectoryName(path)) is { } folder
        && generators.Contains(Path.GetFileName(folder));
}
