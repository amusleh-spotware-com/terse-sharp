using System.Buffers;

namespace TerseSharp.Core.Git;

public static class GitReference
{
    private const string Head = "HEAD";
    private const int ShortestId = 4;
    private const int Sha1 = 40;
    private const int Sha256 = 64;

    private static readonly SearchValues<char> Steps = SearchValues.Create("~^:");
    private static readonly SearchValues<char> Unusable = SearchValues.Create("*?[]<>|\"\\ \t\r\n{}");
    private static readonly SearchValues<char> Hex = SearchValues.Create("0123456789abcdefABCDEF");

    public static IReadOnlyList<string>? Names(string? reference)
    {
        List<string> names = [Head];

        foreach (var range in reference.AsSpan().Split(reference?.Contains("...", StringComparison.Ordinal) is true ? "..." : ".."))
        {
            var end = reference.AsSpan(range);

            if (end.IsWhiteSpace())
                continue;

            if (Named(end) is not { } name)
                return null;

            names.Add(name);
        }

        return names;
    }

    public static bool IsWholeId(ReadOnlySpan<char> name) => name.Length is Sha1 or Sha256 && !name.ContainsAnyExcept(Hex);

    public static string? AbbreviatedId(string name)
    {
        var described = name.LastIndexOf("-g", StringComparison.Ordinal);
        var id = described < 0 ? name.AsSpan() : name.AsSpan(described + 2);

        return id.Length >= ShortestId && !id.ContainsAnyExcept(Hex) ? new string(id[..2]).ToLowerInvariant() : null;
    }

    private static bool IsOfAnotherWorktree(ReadOnlySpan<char> name) =>
        name.StartsWith("main-worktree/", StringComparison.OrdinalIgnoreCase) || name.StartsWith("worktrees/", StringComparison.OrdinalIgnoreCase);

    private static string? Named(ReadOnlySpan<char> end)
    {
        var bare = end.TrimStart('^');
        var step = bare.IndexOfAny(Steps);
        var name = step < 0 ? bare : bare[..step];

        if (name.IsEmpty || name[0] is '/' or '-' || name.ContainsAny(Unusable) || IsOfAnotherWorktree(name))
            return null;

        return name is "@" ? Head : new string(name);
    }
}
