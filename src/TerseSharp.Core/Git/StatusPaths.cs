using System.Buffers;
using System.Text;

namespace TerseSharp.Core.Git;

public static class StatusPaths
{
    private const int MostPaths = 100;
    private const int MostCharacters = 16_000;
    private const int OrdinaryFields = 8;
    private const int UnmergedFields = 10;
    private const string Literal = ":(top,literal)";
    private const string LiteralHere = ":(literal)";

    private static readonly SearchValues<char> Quoted = SearchValues.Create([.. Enumerable.Range(0, ' ').Select(static code => (char)code), '"', '\\', (char)127]);

    public static IReadOnlyList<string>? Changed(ReadOnlySpan<char> porcelain)
    {
        List<string> paths = [];
        var characters = 0;

        foreach (var range in porcelain.Split('\0'))
        {
            var entry = porcelain[range];

            if (entry is ['2', ' ', ..])
                return null;

            if (Named(entry) is not { IsEmpty: false } path)
                continue;

            paths.Add(string.Concat(Literal, path));
            characters += path.Length;
        }

        return paths.Count is > 0 and <= MostPaths && characters <= MostCharacters ? paths : null;
    }

    public static IReadOnlyList<string>? Listed(ReadOnlySpan<char> raw)
    {
        List<string> paths = [];
        var characters = 0;

        foreach (var range in raw.Split('\n'))
        {
            var line = raw[range];

            if (line is not [':', ..] || line.IndexOf('\t') is not (> 0 and var tab))
                continue;

            if (line.Contains('"'))
                return null;

            paths.Add(string.Concat(LiteralHere, line[(tab + 1)..]));
            characters += line.Length;
        }

        return paths.Count is > 0 and <= MostPaths && characters <= MostCharacters ? paths : null;
    }

    public static string? Untracked(ReadOnlySpan<char> porcelain, string folder)
    {
        var prefix = folder.Length is 0 ? string.Empty : folder + "/";
        var listed = new StringBuilder();

        foreach (var range in porcelain.Split('\0'))
        {
            if (porcelain[range] is not ['?', ' ', .. var path])
                continue;

            if (!path.StartsWith(prefix, PathBoundary.Comparison) || path.ContainsAny(Quoted))
                return null;

            listed.Append(path[prefix.Length..]).Append('\n');
        }

        return listed.ToString();
    }

    private static ReadOnlySpan<char> Named(ReadOnlySpan<char> entry) => entry switch
    {
        ['1', ' ', ..] => Skipped(entry, OrdinaryFields),
        ['u', ' ', ..] => Skipped(entry, UnmergedFields),
        _ => default,
    };

    private static ReadOnlySpan<char> Skipped(ReadOnlySpan<char> entry, int fields)
    {
        var rest = entry;

        for (var field = 0; field < fields; field++)
            rest = rest[(rest.IndexOf(' ') + 1)..];

        return rest;
    }
}
