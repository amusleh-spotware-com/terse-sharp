using System.IO.Enumeration;

namespace TerseSharp.Core;

internal static class PathWalk
{
    private const int Workers = 8;

    private static readonly EnumerationOptions Shallow = new() { IgnoreInaccessible = false, AttributesToSkip = 0 };

    public static WalkedTree Under(string root)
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

    private static WalkedTree Listed(Folder top, string root)
    {
        var pending = new Stack<Folder>([top]);
        List<WorkspacePath> listed = [];
        var holdsLinks = false;

        while (pending.TryPop(out var folder))
        {
            holdsLinks |= folder.HoldsLink;

            foreach (var child in folder.Children)
                pending.Push(child);

            if (!WorkspaceFiles.HoldsSessionState(folder.Path) || folder.Path.Equals(root, StringComparison.Ordinal))
                listed.AddRange(folder.Files);
        }

        return new(listed, holdsLinks);
    }

    private static FileSystemEnumerable<Entry> Entries(string directory) =>
        new(directory, static (ref entry) => new(entry.ToSpecifiedFullPath(), entry.IsDirectory, entry.IsDirectory && WorkspaceFiles.IsLinked(ref entry)), Shallow)
        {
            ShouldIncludePredicate = static (ref entry) => !entry.IsDirectory || WorkspaceFiles.Traversable(ref entry) || WorkspaceFiles.IsLinked(ref entry),
        };

    private readonly record struct Entry(string Path, bool IsDirectory, bool IsLinked);

    private sealed class Folder(string path)
    {
        public string Path { get; } = path;

        public List<WorkspacePath> Files { get; } = [];

        public List<Folder> Children { get; } = [];

        public bool HoldsLink { get; private set; }

        public void Read(int prefix)
        {
            try
            {
                foreach (var (entry, isDirectory, isLinked) in Entries(Path))
                {
                    if (isLinked)
                        HoldsLink = true;
                    else if (isDirectory)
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
