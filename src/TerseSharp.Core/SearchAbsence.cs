using System.Buffers;

namespace TerseSharp.Core;

internal static class SearchAbsence
{
    private const int MaxExamined = 1000;

    private static readonly SearchValues<char> Wildcards = SearchValues.Create("*?{[");

    public static string Noted(string answer, string root, TextSearchRequest request, int files)
    {
        if (files > 0)
            return answer;

        foreach (var entry in AbsoluteSearchScope.Entries(request))
        {
            if (Skipped(root, entry) is { } note)
                answer += "\nEXCLUDED  '" + entry + "' " + note;
        }

        return answer;
    }

    private static string? Skipped(string root, string glob)
    {
        var wildcard = glob.AsSpan().IndexOfAny(Wildcards);
        var separator = (wildcard < 0 ? glob.AsSpan() : glob.AsSpan(0, wildcard)).LastIndexOfAny('/', '\\');

        return separator < 0
            ? Named(glob)
            : Path.Combine(root, glob[..separator]) is var directory && PathBoundary.Contains(root, directory) && Directory.Exists(directory)
                ? Inside(root, directory, glob, glob[(separator + 1)..]) ?? Named(glob)
                : null;
    }

    private static string? Inside(string root, string directory, string glob, string rest)
    {
        var hidden = Hidden(root, directory, FileGlob.Compile(glob));
        var probe = hidden ?? Path.Combine(directory, "_");

        return WorkspaceFiles.ExcludedBy(probe, root) is { } rule
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"{(hidden is null ? "points into " + Relative(root, directory) + "," : "matches " + Relative(root, hidden) + " on disk,")} but the search skips '{rule}' - search it with root=\"{directory.Replace('\\', '/')}\" glob=\"{rest}\"; read_text reads any path")
            : null;
    }

    private static string? Named(string glob)
    {
        foreach (var segment in glob.Split('/', '\\')[..^1])
        {
            if (WorkspaceFiles.IsExcludedDirectory(segment))
                return "names '" + segment + "' folders, which every workspace search skips - pass the one you mean as root=";
        }

        return null;
    }

    private static string? Hidden(string root, string directory, FileGlob glob)
    {
        try
        {
            return new DirectoryInfo(directory)
                .EnumerateFiles()
                .Take(MaxExamined)
                .Select(static file => file.FullName)
                .FirstOrDefault(file => glob.MatchesFile(root, file) && WorkspaceFiles.IsExcluded(file, root));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
}
