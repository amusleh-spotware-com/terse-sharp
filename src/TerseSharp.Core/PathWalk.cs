using System.IO.Enumeration;

namespace TerseSharp.Core;

internal static class PathWalk
{
    private const int Workers = 8;

    private static readonly EnumerationOptions Shallow = new() { IgnoreInaccessible = false, AttributesToSkip = 0 };

    public static List<WorkspacePath> Under(string root)
    {
        var prefix = root.Length + (Path.EndsInDirectorySeparator(root) ? 0 : 1);
        var top = new Folder(root);
        Folder[] level = [top];
        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Min(Workers, Environment.ProcessorCount) };

        while (level.Length > 0)
        {
            var current = level;

            Parallel.For(0, current.Length, options, index => current[index].Read(prefix));
            level = [.. current.SelectMany(static folder => folder.Children)];
        }

        return Listed(top, root);
    }

    private static List<WorkspacePath> Listed(Folder top, string root)
    {
        var pending = new Stack<Folder>([top]);
        List<WorkspacePath> listed = [];

        while (pending.TryPop(out var folder))
        {
            foreach (var child in folder.Children)
                pending.Push(child);

            if (!WorkspaceFiles.HoldsSessionState(folder.Path) || folder.Path.Equals(root, StringComparison.Ordinal))
                listed.AddRange(folder.Files);
        }

        return listed;
    }

    private static FileSystemEnumerable<(string Path, bool IsDirectory)> Entries(string directory) =>
        new(directory, static (ref entry) => (entry.ToSpecifiedFullPath(), entry.IsDirectory), Shallow)
        {
            ShouldIncludePredicate = static (ref entry) => !entry.IsDirectory || WorkspaceFiles.Traversable(ref entry),
        };

    private sealed class Folder(string path)
    {
        public string Path { get; } = path;

        public List<WorkspacePath> Files { get; } = [];

        public List<Folder> Children { get; } = [];

        public void Read(int prefix)
        {
            try
            {
                foreach (var (entry, isDirectory) in Entries(Path))
                {
                    if (isDirectory)
                        Children.Add(new Folder(entry));
                    else
                        Files.Add(new WorkspacePath(entry, entry[prefix..]));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Files.Clear();
            }
        }
    }
}
