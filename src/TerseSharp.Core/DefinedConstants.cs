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
        ProjectElement[] elements = [.. own.SelectMany(static file => file.AllChildren).Where(static element => !element.AllParents.Any(static parent => parent is ProjectTargetElement))];

        return new(
            build,
            project.GetPropertyValue(Property).Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            Array.Exists(elements, ChoosesFiles),
            [.. Files(project), .. elements.OfType<ProjectItemElement>().Where(static item => item.ItemType is Compile).Select(item => project.ExpandString(item.Remove + ";" + item.Exclude))],
            [.. own.Select(static file => SourceStamp.Taken(file.FullPath)).Distinct()]);
    }

    private static ProjectRootElement[] OwnFiles(Project project)
    {
        string[] shipped = [.. new[] { project.GetPropertyValue("MSBuildExtensionsPath"), project.GetPropertyValue("NuGetPackageRoot") }.Where(static folder => folder.Length > 0)];

        return [.. project.Imports.Select(static import => import.ImportedProject).Prepend(project.Xml).Where(file => !Array.Exists(shipped, folder => file.FullPath.StartsWith(folder, PathBoundary.Comparison)))];
    }

    private static bool ChoosesFiles(ProjectElement element) => element switch
    {
        ProjectItemElement { ItemType: Compile } item => (item.Remove.Length > 0 || item.Exclude.Length > 0) && Conditioned(item),
        ProjectPropertyElement { Name: Globs or "EnableDefaultCompileItems" or "DefaultItemExcludes" } property => Conditioned(property),
        _ => false,
    };

    private static bool Conditioned(ProjectElement element) =>
        element.Condition is { Length: > 0 } || element.AllParents.Any(static parent => parent is ProjectChooseElement || parent.Condition is { Length: > 0 });
}
