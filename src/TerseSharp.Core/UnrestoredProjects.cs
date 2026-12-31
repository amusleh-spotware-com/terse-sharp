using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public static class UnrestoredProjects
{
    public static string[] Find(Solution solution) => Find(solution, IsUnrestored);

    public static string[] Find(LoadedWorkspace workspace) => workspace.Indexes.Restored.Unrestored(workspace.Solution);

    internal static string[] Find(IEnumerable<Project> projects) => Find(projects, IsUnrestored);

    internal static bool IsRestoredInPlace(Project project) =>
        project.FilePath is { Length: > 0 } path && RestoredInPlace(path, project.CompilationOutputInfo.AssemblyPath);

    public static string[] Find(Solution solution, Func<Project, bool> isUnrestored) => Find(solution.Projects, isUnrestored);

    private static string[] Find(IEnumerable<Project> projects, Func<Project, bool> isUnrestored)
    {
        var seen = new HashSet<string>(StringComparer.FromComparison(PathBoundary.Comparison));
        var missing = new List<string>();

        foreach (var project in projects)
        {
            if (project.FilePath is { Length: > 0 } path && seen.Add(path) && isUnrestored(project))
                missing.Add(path);
        }

        return [.. missing];
    }

    public static bool IsUnrestored(string projectPath) =>
        !AssetsPresent(projectPath) && ProjectGlobs.Memoized(projectPath);

    public static bool AssetsPresent(string projectPath) =>
        File.Exists(EvaluatedAssets(projectPath) ?? DefaultAssets(projectPath));

    internal static bool DeclaresTestPackage(Project project)
    {
        if (project.FilePath is not { Length: > 0 } path)
            return false;

        MsBuildBootstrap.Ensure();

        return ProjectGlobs.DeclaresTestPackage(path, OtherConfiguration.Framework(project.Name, path), evaluate: !RestoredInPlace(path, project.CompilationOutputInfo.AssemblyPath));
    }

    private static string? EvaluatedAssets(string projectPath)
    {
        MsBuildBootstrap.Ensure();

        return ProjectGlobs.AssetsFile(projectPath);
    }

    private static bool IsUnrestored(Project project) =>
        project.FilePath is { Length: > 0 } path
        && !RestoredInPlace(path, project.CompilationOutputInfo.AssemblyPath)
        && IsUnrestored(path);

    private static bool RestoredInPlace(string projectPath, string? intermediateAssembly) =>
        File.Exists(DefaultAssets(projectPath)) && UsesDefaultFolder(projectPath, intermediateAssembly);

    internal static bool UsesDefaultFolder(string projectPath, string? intermediateAssembly)
    {
        if (intermediateAssembly is not { Length: > 0 })
            return true;

        var folder = Path.Combine(Path.GetDirectoryName(projectPath) ?? string.Empty, "obj");

        return PathBoundary.Contains(folder, intermediateAssembly)
            && !PathBoundary.Contains(Path.Combine(folder, Path.GetFileNameWithoutExtension(projectPath)), intermediateAssembly);
    }

    private static string DefaultAssets(string projectPath) =>
        Path.Combine(Path.GetDirectoryName(projectPath) ?? string.Empty, "obj", "project.assets.json");
}
