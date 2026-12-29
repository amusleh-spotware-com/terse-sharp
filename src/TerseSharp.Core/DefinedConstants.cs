using Microsoft.Build.Construction;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Exceptions;

namespace TerseSharp.Core;

internal readonly record struct ProjectBuild(string Path, Dictionary<string, string> Properties);

internal static class DefinedConstants
{
    private const string Property = "DefineConstants";
    private const string Globs = "EnableDefaultItems";
    private const string Compile = "Compile";

    private static readonly char[] Separators = [';', ',', ' '];

    public static EvaluatedBuild[]? Evaluate(ProjectBuild[] builds, CancellationToken cancellationToken)
    {
        var known = Array.ConvertAll(builds, KnownBuilds.Find);

        if (Array.TrueForAll(known, static build => build is not null))
            return [.. known.OfType<EvaluatedBuild>()];

        try
        {
            return Evaluated(builds, cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidProjectFileException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static string[][] Files(ProjectBuild[] builds)
    {
        lock (ProjectGlobs.EvaluationGate)
        {
            using var collection = new ProjectCollection();

            return Array.ConvertAll(builds, build => Files(collection.LoadProject(build.Path, build.Properties, null)));
        }
    }

    private static string[] Files(Project project) =>
        [.. project.GetItems(Compile).Select(static item => item.GetMetadataValue("FullPath"))];

    private static EvaluatedBuild[] Evaluated(ProjectBuild[] builds, CancellationToken cancellationToken)
    {
        lock (ProjectGlobs.EvaluationGate)
        {
            using var collection = new ProjectCollection();

            return Array.ConvertAll(builds, build =>
            {
                cancellationToken.ThrowIfCancellationRequested();

                return KnownBuilds.Find(build) ?? KnownBuilds.Kept(Evaluated(collection, build));
            });
        }
    }

    private static EvaluatedBuild Evaluated(ProjectCollection collection, ProjectBuild build)
    {
        var project = collection.LoadProject(build.Path, new Dictionary<string, string>(build.Properties, StringComparer.Ordinal) { [Globs] = "false" }, null);
        var own = OwnFiles(project);

        return new(
            build,
            project.GetPropertyValue(Property).Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            Files(project),
            FileChoices.Of(project, own),
            [.. own.Select(static file => file.FullPath).Concat(FileChoices.Watched(build.Path)).Distinct(PathBoundary.Comparer).Select(SourceStamp.Taken)]);
    }

    private static ProjectRootElement[] OwnFiles(Project project)
    {
        string[] shipped = [.. new[] { project.GetPropertyValue("MSBuildExtensionsPath"), project.GetPropertyValue("NuGetPackageRoot") }.Where(static folder => folder.Length > 0)];

        return [.. project.Imports.Select(static import => import.ImportedProject).Prepend(project.Xml).Where(file => !Array.Exists(shipped, folder => file.FullPath.StartsWith(folder, PathBoundary.Comparison)))];
    }
}
