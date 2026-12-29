using Microsoft.Build.Evaluation;
using Microsoft.Build.Exceptions;

namespace TerseSharp.Core.CodeRules;

internal static class PackageProperties
{
    private const string Packable = "IsPackable";

    private static readonly string[] Signs = [Packable, "PackageId", "GeneratePackageOnBuild", "PackAsTool", "PackageTags", "PackageLicenseExpression"];

    public static bool AreDeclared(string projectPath)
    {
        try
        {
            return Evaluated(projectPath);
        }
        catch (Exception exception) when (exception is InvalidProjectFileException or IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static bool Evaluated(string projectPath)
    {
        lock (ProjectGlobs.EvaluationGate)
        {
            using var collection = new ProjectCollection();
            var project = collection.LoadProject(projectPath);
            var sdk = project.GetPropertyValue("MSBuildExtensionsPath");

            return !IsOff(project.GetPropertyValue(Packable)) && Array.Exists(Signs, name => IsOwn(project.GetProperty(name), sdk));
        }
    }

    private static bool IsOwn(ProjectProperty? property, string sdk) =>
        property is { EvaluatedValue: { Length: > 0 } value, Xml.ContainingProject.FullPath: var file }
        && !IsOff(value)
        && !file.StartsWith(sdk, PathBoundary.Comparison);

    private static bool IsOff(string value) => string.Equals(value, bool.FalseString, StringComparison.OrdinalIgnoreCase);
}
