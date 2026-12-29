using Microsoft.Build.Evaluation;
using Microsoft.Build.Exceptions;

namespace TerseSharp.Core;

internal readonly record struct ProjectBuild(string Path, Dictionary<string, string> Properties);

internal static class DefinedConstants
{
    private const string Property = "DefineConstants";

    private static readonly Dictionary<string, string> WithoutGlobs = new() { ["EnableDefaultItems"] = "false" };
    private static readonly char[] Separators = [';', ',', ' '];

    public static string[][]? Evaluate(ProjectBuild[] builds)
    {
        try
        {
            return Evaluated(builds);
        }
        catch (Exception exception) when (exception is InvalidProjectFileException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string[][] Evaluated(ProjectBuild[] builds)
    {
        lock (ProjectGlobs.EvaluationGate)
        {
            using var collection = new ProjectCollection(WithoutGlobs);

            return Array.ConvertAll(builds, build => Constants(collection, build));
        }
    }

    private static string[] Constants(ProjectCollection collection, ProjectBuild build) => collection
        .LoadProject(build.Path, build.Properties, null)
        .GetPropertyValue(Property)
        .Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
