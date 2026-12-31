using System.Collections.Concurrent;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Exceptions;

namespace TerseSharp.Core;

public static class ProjectGlobs
{
    private const int MaxRememberedProjects = 256;
    private const string FrameworkProperty = "TargetFramework";
    private const string SharedProperties = "Directory.Build.props";
    private static readonly string[] PageProperties = ["EnableDefaultItems", "EnableDefaultContentItems", "EnableDefaultRazorComponentItems", "EnableDefaultRazorGenerateItems"];
    private static readonly ConcurrentDictionary<ShapeKey, ProjectShape> Shapes = new();

    internal static readonly Lock EvaluationGate = new();

    public static bool? CompilesByGlob(string projectPath) => Shape(projectPath)?.Globs;

    public static bool Memoized(string projectPath) => Remembered(projectPath) is { Globs: true };

    internal static bool IncludesPages(string projectPath) => Remembered(projectPath) is { Pages: true };

    internal static string? AssetsFile(string projectPath) => Remembered(projectPath)?.AssetsFile;

    internal static bool DeclaresTestPackage(string projectPath, string? framework, bool evaluate) =>
        (evaluate ? Remembered(projectPath, framework) : Known(projectPath)) is { Tests: true };

    private static ProjectShape? Known(string projectPath) =>
        Stamp(projectPath) is { } key && Shapes.TryGetValue(key, out var known) ? known : null;

    private static ProjectShape? Shape(string projectPath, string? framework = null)
    {
        try
        {
            return Evaluated(projectPath, framework);
        }
        catch (Exception exception) when (exception is InvalidProjectFileException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static ProjectShape Evaluated(string projectPath, string? framework)
    {
        var chosen = framework is null ? null : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [FrameworkProperty] = framework };

        lock (EvaluationGate)
        {
            using var collection = new ProjectCollection();
            var project = collection.LoadProject(projectPath, chosen, null);

            try
            {
                return new(
                    Sdk(project) && Enabled(project, "EnableDefaultItems") && Enabled(project, "EnableDefaultCompileItems"),
                    Rooted(project.DirectoryPath, project.GetPropertyValue("ProjectAssetsFile")),
                    project.GetItems("PackageReference").Any(static package => TestFrameworks.IsPackage(package.EvaluatedInclude)))
                {
                    Pages = Sdk(project) && Array.TrueForAll(PageProperties, property => Enabled(project, property)),
                };
            }
            finally
            {
                collection.UnloadProject(project);
            }
        }
    }

    private static string? Rooted(string directory, string assets) =>
        assets.Length is 0 ? null : Path.GetFullPath(Path.Combine(directory, assets.Replace('\\', Path.DirectorySeparatorChar)));

    private static bool Sdk(Project project) =>
        string.Equals(project.GetPropertyValue("UsingMicrosoftNETSdk"), "true", StringComparison.OrdinalIgnoreCase);

    private static bool Enabled(Project project, string property) =>
        !string.Equals(project.GetPropertyValue(property), "false", StringComparison.OrdinalIgnoreCase);

    private static ProjectShape? Remembered(string projectPath, string? framework = null)
    {
        if (Stamp(projectPath) is not { } stamped)
            return null;

        var key = stamped with { Framework = framework };

        if (Shapes.TryGetValue(key, out var known))
            return known;

        var shape = Shape(projectPath, framework) ?? default;

        if (Shapes.Count >= MaxRememberedProjects)
            Shapes.Clear();

        Shapes[key] = shape;

        return shape;
    }

    private static ShapeKey? Stamp(string path)
    {
        try
        {
            var file = new FileInfo(path);

            return new ShapeKey(path, file.LastWriteTimeUtc, file.Length, SharedStamp(file.Directory));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static DateTime SharedStamp(DirectoryInfo? directory)
    {
        for (var current = directory; current is not null; current = current.Parent)
        {
            var shared = new FileInfo(Path.Combine(current.FullName, SharedProperties));

            if (shared.Exists)
                return shared.LastWriteTimeUtc;
        }

        return default;
    }

    private readonly record struct ProjectShape(bool Globs, string? AssetsFile, bool Tests)
    {
        public bool Pages { get; init; }
    }

    private readonly record struct ShapeKey(string Path, DateTime LastWriteUtc, long Length, DateTime SharedWriteUtc)
    {
        public string? Framework { get; init; }
    }
}
