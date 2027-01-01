using Microsoft.Build.Evaluation;
using Microsoft.Build.Exceptions;

namespace TerseSharp.Core;

public static class ProjectEvaluation
{
    private static Result<string> Evaluated(LoadedWorkspace workspace, string projectPath, string? name)
    {
        var root = workspace.Root;

        try
        {
            var evaluated = workspace.Indexes.Evaluations.Of(projectPath, path => Read(root, path));

            return Result.Ok(Rendered(PositionFormat.Relative(root, projectPath), evaluated.Declared, name));
        }
        catch (Exception exception) when (exception is InvalidProjectFileException or IOException or UnauthorizedAccessException)
        {
            return Result.Fail<string>(Errors.Invalid(
                "MSBuild could not evaluate " + PositionFormat.Relative(root, projectPath) + ": " + exception.Message,
                "build the project once, or restore it, so its imports resolve"));
        }
    }

    public static Task<Result<string>> Properties(LoadedWorkspace workspace, string projectPath, string? name, CancellationToken cancellationToken)
    {
        if (!File.Exists(projectPath))
            return Task.FromResult(Result.Fail<string>(Errors.DocumentNotFound(projectPath)));

        return Task.Run(() => Evaluated(workspace, projectPath, name), cancellationToken);
    }

    private static string Rendered(string relative, DeclaredProperty[] declared, string? name)
    {
        var response = new ResponseBuilder("project_properties", relative);
        var kept = name is { Length: > 0 } ? Array.FindAll(declared, property => property.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) : declared;

        response.Summary(kept.Length, kept.Length, "properties", "name=");

        foreach (var property in kept)
            response.Line(property.Line);

        return response.ToString();
    }

    internal static EvaluatedProperties Read(string root, string projectPath)
    {
        lock (ProjectGlobs.EvaluationGate)
        {
            using var collection = new ProjectCollection();
            var project = collection.LoadProject(projectPath);

            try
            {
                DeclaredProperty[] declared = [.. project.Properties.Select(property => Declared(root, property)).OfType<DeclaredProperty>()];

                Array.Sort(declared, static (left, right) => string.CompareOrdinal(left.Line, right.Line));

                return new(declared, EvaluationInputs.Of(root, project));
            }
            finally
            {
                collection.UnloadProject(project);
            }
        }
    }

    private static DeclaredProperty? Declared(string root, ProjectProperty property) =>
        property.Xml?.ContainingProject?.FullPath is { Length: > 0 } file && PathBoundary.Contains(root, file)
            ? new(property.Name, property.Name + " = " + property.EvaluatedValue + "  " + PositionFormat.Relative(root, file))
            : null;

    public static string[]? Values(string projectPath, string[] names, IDictionary<string, string>? globalProperties = null)
    {
        try
        {
            lock (ProjectGlobs.EvaluationGate)
            {
                using var collection = new ProjectCollection();
                var project = globalProperties is null ? collection.LoadProject(projectPath) : collection.LoadProject(projectPath, globalProperties, null);

                try
                {
                    return [.. names.Select(project.GetPropertyValue)];
                }
                finally
                {
                    collection.UnloadProject(project);
                }
            }
        }
        catch (Exception exception) when (exception is InvalidProjectFileException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
