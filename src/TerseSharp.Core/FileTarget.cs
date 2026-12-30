using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class FileTarget
{
    public static TerseError? Taken(LoadedWorkspace workspace, Document? beside, string name) =>
        Path.GetDirectoryName(beside?.FilePath) is { } folder && Path.Combine(folder, name + ".cs") is var target && File.Exists(target)
            ? new TerseError(
                TerseErrorCode.NameTaken,
                PositionFormat.Relative(workspace.Root, target) + " already exists, and this call would replace what it holds",
                "add the type to that file with add_member path=, or move the file away first")
            : null;
}
