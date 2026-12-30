using System.Collections.Frozen;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct OwnedFile(string Path, string Folder);

internal sealed class OmittedIndex
{
    private Listed? listed;

    public OwnedFile[] Beneath(LoadedWorkspace workspace, SolutionWords words)
    {
        var paths = workspace.Indexes.Paths();

        if (Volatile.Read(ref listed) is { } known && ReferenceEquals(known.Paths, paths) && ReferenceEquals(known.Documents, words.Documents))
            return known.Files;

        var files = Omitted(paths.Paths, workspace.Solution, workspace.Root);

        Volatile.Write(ref listed, new Listed(paths, words.Documents, files));

        return files;
    }

    private static OwnedFile[] Omitted(ReadOnlySpan<WorkspacePath> files, Solution solution, string root)
    {
        var folders = Folders(files).GetAlternateLookup<ReadOnlySpan<char>>();
        List<OwnedFile> found = [];

        foreach (var file in files)
        {
            if (IsOmitted(file.FullPath, solution, root) && Owner(file.FullPath, folders) is { } owner)
                found.Add(new(file.FullPath, owner));
        }

        return [.. found];
    }

    private static bool IsOmitted(string path, Solution solution, string root) => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
        && solution.GetDocumentIdsWithFilePath(path).IsEmpty
        && !GeneratedCode.IsBuildOutput(root, path);

    private static FrozenSet<string> Folders(ReadOnlySpan<WorkspacePath> files)
    {
        List<string> folders = [];

        foreach (var file in files)
        {
            if (SolutionFile.IsProjectFile(file.FullPath) && Path.GetDirectoryName(file.FullPath) is { } folder)
                folders.Add(folder);
        }

        return folders.ToFrozenSet(PathBoundary.Comparer);
    }

    private static string? Owner(ReadOnlySpan<char> file, FrozenSet<string>.AlternateLookup<ReadOnlySpan<char>> folders)
    {
        for (var folder = Path.GetDirectoryName(file); !folder.IsEmpty; folder = Path.GetDirectoryName(folder))
        {
            if (folders.TryGetValue(folder, out var owner))
                return owner;
        }

        return null;
    }

    private sealed record Listed(PathIndex Paths, object Documents, OwnedFile[] Files);
}
