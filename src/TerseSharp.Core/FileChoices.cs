using Microsoft.Build.Construction;
using Microsoft.Build.Evaluation;

namespace TerseSharp.Core;

internal static class FileChoices
{
    private static readonly string[] Properties = ["EnableDefaultCompileItems", "DefaultItemExcludes", "DefaultItemExcludesInProjectFolder"];

    private static readonly string[] OutputFolders = ["BaseOutputPath", "BaseIntermediateOutputPath"];

    private static readonly string[] SharedNames = ["Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props"];

    public static string[] Of(Project project, ProjectRootElement[] own) =>
    [
        .. project.GetItems("Compile").Select(static item => item.GetMetadataValue("FullPath")),
        .. Kept(Properties.SelectMany(name => project.GetPropertyValue(name).Split(';')), [.. OutputFolders.Select(name => Slashed(project.GetPropertyValue(name))).Where(static folder => folder.Length > 0)]),
        .. own.SelectMany(static file => file.AllChildren)
            .Where(static element => IsChoice(element) && !element.AllParents.Any(static parent => parent is ProjectTargetElement))
            .SelectMany(Written)
            .Select(project.ExpandString),
    ];

    public static IEnumerable<string> Watched(string projectPath)
    {
        yield return projectPath + ".user";

        foreach (var name in SharedNames)
        {
            for (var folder = Path.GetDirectoryName(projectPath); folder is { Length: > 0 }; folder = Path.GetDirectoryName(folder))
            {
                var shared = Path.Combine(folder, name);

                yield return shared;

                if (File.Exists(shared))
                    break;
            }
        }
    }

    private static IEnumerable<string> Kept(IEnumerable<string> excluded, string[] outputs) =>
        excluded.Where(pattern => !Array.Exists(outputs, folder => Slashed(pattern).StartsWith(folder, PathBoundary.Comparison)));

    private static string Slashed(string path) => path.Replace('\\', '/');

    private static bool IsChoice(ProjectElement element) =>
        element is ProjectItemElement { ItemType: "Compile" } or ProjectPropertyElement { Name: "EnableDefaultItems" };

    private static IEnumerable<string> Written(ProjectElement element) => element.AllParents
        .Prepend(element)
        .SelectMany(Conditions)
        .Prepend(element is ProjectItemElement item ? item.Remove + ";" + item.Exclude : (element as ProjectPropertyElement)?.Value)
        .OfType<string>();

    private static IEnumerable<string?> Conditions(ProjectElement element) => element is ProjectChooseElement choose
        ? choose.WhenElements.Select(static when => when.Condition)
        : [element.Condition];
}
