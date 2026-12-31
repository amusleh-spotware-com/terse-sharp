using System.Buffers;
using Microsoft.Build.Construction;
using Microsoft.Build.Evaluation;

namespace TerseSharp.Core;

internal static class SkippedImports
{
    private const string OwnFolder = "$(MSBuildThisFileDirectory)";

    private static readonly SearchValues<char> Patterns = SearchValues.Create("*?$");

    public static string[]? Of(Project project)
    {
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

    private static string? PathOf(Project project, ProjectRootElement file, ProjectImportElement import)
    {
        var written = project.ExpandString(import.Project.Replace(OwnFolder, Path.Join(file.DirectoryPath, "/"), StringComparison.OrdinalIgnoreCase));

        return written.AsSpan().IsWhiteSpace() || written.AsSpan().ContainsAny(Patterns)
            ? null
            : Path.GetFullPath(Path.Combine(file.DirectoryPath, written.Replace('\\', Path.DirectorySeparatorChar)));
    }
}
