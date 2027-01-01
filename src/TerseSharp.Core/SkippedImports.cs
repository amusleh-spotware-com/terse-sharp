using System.Buffers;
using Microsoft.Build.Construction;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Exceptions;

namespace TerseSharp.Core;

internal static class SkippedImports
{
    private const string OwnFolder = "$(MSBuildThisFileDirectory)";

    private static readonly SearchValues<char> Patterns = SearchValues.Create("*?$");

    public static string[]? Of(string root, Project project)
    {
        if (Array.Exists(DefinedConstants.OwnFiles(project), file => !PathBoundary.Contains(root, file.FullPath) && file.AllChildren.Any(AsksTheDisk)))
            return null;

        var followed = project.Imports.Select(static import => import.ImportingElement).ToHashSet();
        List<string> skipped = [];

        foreach (var file in DefinedConstants.OwnFiles(project))
        {
            foreach (var import in file.Imports.Where(import => import.Sdk is not { Length: > 0 } && !followed.Contains(import)))
            {
                if (PathOf(project, file, import) is not { } path)
                    return null;

                skipped.Add(path);
            }
        }

        return [.. skipped];
    }

    private static bool AsksTheDisk(ProjectElement element) => element switch
    {
        ProjectImportElement => false,
        ProjectPropertyElement property when property.Value.Contains("$([", StringComparison.Ordinal) => true,
        _ => element.Condition.Contains("Exists(", StringComparison.OrdinalIgnoreCase),
    };

    private static string? Expanded(Project project, string text)
    {
        try
        {
            return project.ExpandString(text);
        }
        catch (InvalidProjectFileException)
        {
            return null;
        }
    }

    private static string? PathOf(Project project, ProjectRootElement file, ProjectImportElement import)
    {
        var written = Expanded(project, import.Project.Replace(OwnFolder, Path.Join(file.DirectoryPath, "/"), StringComparison.OrdinalIgnoreCase));

        return written is null || written.AsSpan().IsWhiteSpace() || written.AsSpan().ContainsAny(Patterns)
            ? null
            : Path.GetFullPath(Path.Combine(file.DirectoryPath, written.Replace('\\', Path.DirectorySeparatorChar)));
    }
}
