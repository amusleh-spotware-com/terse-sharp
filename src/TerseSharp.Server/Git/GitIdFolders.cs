using System.Buffers;

namespace TerseSharp.Server.Git;

internal static class GitIdFolders
{
    private const int ShortestId = 4;
    private const int FolderName = 2;

    private static readonly SearchValues<char> Hex = SearchValues.Create("0123456789abcdef");

    public static string[] Of(GitPlace place, string text, string linePrefix)
    {
        HashSet<string> folders = [with(PathBoundary.Comparer)];
        var found = folders.GetAlternateLookup<ReadOnlySpan<char>>();

        foreach (var line in text.AsSpan().EnumerateLines())
        {
            if (!line.StartsWith(linePrefix, StringComparison.Ordinal))
                continue;

            for (var rest = line; NextId(ref rest) is { IsEmpty: false } id;)
                found.Add(id[..FolderName]);
        }

        return [.. folders.Select(folder => Path.Join(place.Objects, folder))];
    }

    private static ReadOnlySpan<char> NextId(ref ReadOnlySpan<char> rest)
    {
        while (rest.IndexOfAny(Hex) is var start and >= 0)
        {
            var tail = rest[start..];
            var length = tail.IndexOfAnyExcept(Hex) is var end and >= 0 ? end : tail.Length;

            rest = tail[length..];

            if (length >= ShortestId)
                return tail[..length];
        }

        return default;
    }
}
