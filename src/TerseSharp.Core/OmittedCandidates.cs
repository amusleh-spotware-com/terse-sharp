using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class OmittedCandidates
{
    public static async Task<string[]> OfAsync(OmittedScope scope, CancellationToken cancellationToken)
    {
        string[] projects =
        [
            .. scope.Reach.Documents
                .Select(static document => document.Project.FilePath)
                .OfType<string>()
                .Distinct(PathBoundary.Comparer),
        ];
        var found = Beneath(scope, projects);

        foreach (var project in projects)
            found.UnionWith((await LinkedSources.OfAsync(project, cancellationToken).ConfigureAwait(false)).Where(path => IsOmitted(scope, path)));

        var generators = Generators(scope.Workspace.Solution);

        return [.. found.Where(path => !IsEmitted(path, generators))];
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
