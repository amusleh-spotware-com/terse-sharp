using System.IO.Enumeration;

namespace TerseSharp.Core;

public static class WorkspaceFiles
{
    private static readonly string[] ExcludedDirectories =
        ["bin", "obj", ".git", "node_modules", ".vs", ".idea", "artifacts", "TestResults"];

    private const string ClaudeDirectory = ".claude";

    private static readonly string[] AuthoredUnderClaude = ["commands", "agents", "skills", "hooks"];

    private static readonly string[] TemporaryExtensions = [".tmp", ".swp", ".swx", ".orig", ".rej"];

    public static IEnumerable<string> Enumerate(string root, Func<string, bool> include) => Walk(root, include, asked: true);

    public static bool IsExcludedDirectory(string name) =>
        ExcludedDirectories.Contains(name, StringComparer.OrdinalIgnoreCase);

    public static bool IsExcluded(string file, string root)
    {
        var relative = RootedPath.Relative(root, file);

        return IsSessionState(relative) || HoldsSegment(relative, ExcludedDirectories);
    }

    private static bool IsSessionState(ReadOnlySpan<char> relativePath)
    {
        var remaining = relativePath;

        for (var separator = remaining.IndexOfAny('/', '\\'); separator >= 0; separator = remaining.IndexOfAny('/', '\\'))
        {
            var segment = remaining[..separator];

            remaining = remaining[(separator + 1)..];

            if (segment.Equals(ClaudeDirectory, StringComparison.OrdinalIgnoreCase))
                return remaining.IndexOfAny('/', '\\') is var next && (next < 0 || !Matches(remaining[..next], AuthoredUnderClaude));
        }

        return false;
    }

    public static bool IsTemporary(string path)
    {
        var name = Path.GetFileName(path.AsSpan());

        return name.EndsWith('~')
            || name.StartsWith("~$", StringComparison.Ordinal)
            || name.StartsWith(".#", StringComparison.Ordinal)
            || Matches(Path.GetExtension(path.AsSpan()), TemporaryExtensions);
    }

    internal static bool Matches(ReadOnlySpan<char> extension, string[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (extension.Equals(candidate, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    public static IEnumerable<string> Within(string directory, int depth, bool asked) => Walk(directory, static _ => true, asked, depth);

    public static IEnumerable<string> Named(string directory, string child) => IsExcludedDirectory(child)
        ? []
        : Entries(directory, Directory.EnumerateDirectories).Where(path =>
            Path.GetFileName(path.AsSpan()).Equals(child, StringComparison.OrdinalIgnoreCase) && !IsSessionDirectory(path));

    private static IEnumerable<string> Walk(string directory, Func<string, bool> include, bool asked = false, int depth = int.MaxValue)
    {
        if (asked || !HoldsSessionState(directory))
        {
            foreach (var file in Entries(directory, Directory.EnumerateFiles).Where(include))
                yield return file;
        }

        if (depth is 0)
            yield break;

        foreach (var child in Entries(directory, Directory.EnumerateDirectories).Where(Traversable))
        {
            foreach (var file in Walk(child, include, depth: depth - 1))
                yield return file;
        }
    }

    public static bool Traversable(string directory) =>
        !IsExcludedDirectory(Path.GetFileName(directory)) && !IsSessionDirectory(directory) && !IsLink(directory);

    private static bool IsSessionDirectory(string directory) =>
        IsSessionDirectory(Path.GetDirectoryName(directory.AsSpan()), Path.GetFileName(directory.AsSpan()));

    private static bool IsSessionDirectory(ReadOnlySpan<char> parent, ReadOnlySpan<char> name) =>
        Path.GetFileName(parent).Equals(ClaudeDirectory, StringComparison.OrdinalIgnoreCase)
        && !Matches(name, AuthoredUnderClaude);

    public static bool IsLinked(ref FileSystemEntry entry) =>
        (entry.Attributes & FileAttributes.ReparsePoint) != 0 && !entry.FileName.Equals(".git", StringComparison.OrdinalIgnoreCase);

    public static bool Traversable(ref FileSystemEntry entry) =>
        (entry.Attributes & FileAttributes.ReparsePoint) == 0
        && !Matches(entry.FileName, ExcludedDirectories)
        && !IsSessionDirectory(entry.Directory, entry.FileName);

    private static bool IsLink(string directory)
    {
        try
        {
            return File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint);
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static string[] Entries(string directory, Func<string, IEnumerable<string>> enumerate)
    {
        try
        {
            return [.. enumerate(directory)];
        }
        catch (IOException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
    }

    public static bool HoldsSessionState(ReadOnlySpan<char> directory) =>
        Path.GetFileName(directory).Equals(ClaudeDirectory, StringComparison.OrdinalIgnoreCase);

    private static readonly string[] GitInternals = [".git"];

    public static bool IsGitPath(string file, string root) =>
        HoldsSegment(RootedPath.Relative(root, file), GitInternals);

    private static bool HoldsSegment(ReadOnlySpan<char> relativePath, string[] names)
    {
        var remaining = relativePath;

        while (!remaining.IsEmpty)
        {
            var separator = remaining.IndexOfAny('/', '\\');

            if (Matches(separator < 0 ? remaining : remaining[..separator], names))
                return true;

            remaining = separator < 0 ? default : remaining[(separator + 1)..];
        }

        return false;
    }

    public static string? ExcludedBy(string file, string root) => IsExcluded(file, root)
        ? FirstExcludedSegment(Path.GetRelativePath(root, file)) ?? ClaudeDirectory + " session state"
        : null;

    private static string? FirstExcludedSegment(ReadOnlySpan<char> relativePath)
    {
        var remaining = relativePath;

        while (!remaining.IsEmpty)
        {
            var separator = remaining.IndexOfAny('/', '\\');
            var segment = separator < 0 ? remaining : remaining[..separator];

            if (Matches(segment, ExcludedDirectories))
                return new string(segment);

            remaining = separator < 0 ? default : remaining[(separator + 1)..];
        }

        return null;
    }
}
