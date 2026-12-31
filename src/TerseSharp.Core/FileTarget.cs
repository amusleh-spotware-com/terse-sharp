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

    public static TerseError? Taken(LoadedWorkspace workspace, Document? beside, string name) =>
        beside is not null && Beside(beside, name) is var target && File.Exists(target)
            ? new TerseError(
                TerseErrorCode.NameTaken,
                PositionFormat.Relative(workspace.Root, target) + " already exists, and this call would replace what it holds",
                "add the type to that file with add_member path=, or move the file away first")
            : null;
}
