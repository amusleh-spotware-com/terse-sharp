using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct OmittedPaths(string[] Paths, bool Unchecked, string[] Unread);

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

        var linked = await LinkedAsync(projects, scope, cancellationToken).ConfigureAwait(false);

        found.UnionWith(linked.Paths.Where(path => IsOmitted(scope, path)));

        var generators = Generators(scope.Workspace.Solution);

        return linked with { Paths = [.. found.Where(path => !IsEmitted(path, generators))] };
    }

    private static async Task<OmittedPaths> LinkedAsync(Project[] projects, OmittedScope scope, CancellationToken cancellationToken)
    {
        var axes = scope.Workspace.Load.Axes;
        List<LinkedFiles> written = [with(projects.Length)];

        foreach (var project in projects)
            written.Add(await LinkedSources.OfAsync(project.FilePath ?? string.Empty, cancellationToken).ConfigureAwait(false));

        List<Project> open = [.. projects.Where((project, index) => written[index].Open is not [] || ConfigurationBuilds.AreKnown(project, axes))];

        var evaluated = await ConfigurationBuilds.LinkedAsync(open, axes, scope.Budget, cancellationToken).ConfigureAwait(false);

        return new(
            [.. written.SelectMany(static linked => linked.Sources), .. evaluated ?? []],
            evaluated is null,
            [.. written.SelectMany(static linked => linked.Unread).Distinct(PathBoundary.Comparer)]);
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
