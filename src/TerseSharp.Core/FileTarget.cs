using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class FileTarget
{
    public static string Beside(Document sibling, string name)
    {
        var own = Path.GetDirectoryName(sibling.FilePath) ?? string.Empty;
        var folder = Path.GetDirectoryName(sibling.Project.FilePath) is { Length: > 0 } project && !PathBoundary.Contains(project, own) ? project : own;

        return Path.Combine(folder, name + ".cs");
    }

    public static async Task<TerseError?> ListedAsync(LoadedWorkspace workspace, Document document, CancellationToken cancellationToken)
    {
        var name = Path.GetFileName(document.FilePath);
        var projects = workspace.Solution.GetDocumentIdsWithFilePath(document.FilePath).Select(id => workspace.Solution.GetProject(id.ProjectId)?.FilePath).OfType<string>().Distinct(PathBoundary.Comparer);

        foreach (var project in projects.Where(File.Exists))
        {
            if (name is { Length: > 0 } && (await File.ReadAllTextAsync(project, cancellationToken).ConfigureAwait(false)).Contains(name, StringComparison.OrdinalIgnoreCase))
            {
                return Errors.Invalid(
                    PositionFormat.Relative(workspace.Root, project) + " lists " + name + " by name, and moving its only type would delete that file and break the build",
                    "rename the file and that item together: write_text the new file, edit_text the project file, then write_text delete=true the old one");
            }
        }

        return null;
    }

    public static TerseError? Taken(LoadedWorkspace workspace, Document? beside, string name) =>
        beside is not null && Beside(beside, name) is var target && File.Exists(target)
            ? new TerseError(
                TerseErrorCode.NameTaken,
                PositionFormat.Relative(workspace.Root, target) + " already exists, and this call would replace what it holds",
                "add the type to that file with add_member path=, or move the file away first")
            : null;
}
