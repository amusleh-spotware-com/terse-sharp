using System.Buffers;

namespace TerseSharp.Core;

internal sealed class GlobShape
{
    private const string AnyDepth = "**";
    private const char FirstPlain = ' ';
    private const char LastPlain = '~';

    private static readonly SearchValues<char> FoldedOntoAscii = SearchValues.Create("\n\u0130\u0131\u017F\u212A");

    private readonly GlobSegment[][] alternatives;

    private GlobShape(GlobSegment[][] alternatives) => this.alternatives = alternatives;

    public static GlobShape? Of(string glob)
    {
        var normalized = glob.Replace('\\', '/');

        if (normalized.Contains('?', StringComparison.Ordinal) || !IsPlain(normalized) || GlobBraces.Expanded(normalized) is not { } expanded)
            return null;

        var alternatives = new GlobSegment[expanded.Count][];

        for (var index = 0; index < alternatives.Length; index++)
        {
            if (Segments(expanded[index]) is not { } segments)
                return null;

            alternatives[index] = segments;
        }

        return new(alternatives);
    }

    public static bool Covers(ReadOnlySpan<char> path) => !path.ContainsAny(FoldedOntoAscii);

    private static bool IsPlain(ReadOnlySpan<char> glob) => !glob.ContainsAnyExceptInRange(FirstPlain, LastPlain);

    public bool Matches(ReadOnlySpan<char> path)
    {
        var file = path.LastIndexOfAny('/', '\\') + 1;

        foreach (var segments in alternatives)
        {
            if (segments[^1].Matches(path[file..]) && Reaches(segments.AsSpan(0, segments.Length - 1), path[..file]))
                return true;
        }

        return false;
    }

    private static bool Reaches(ReadOnlySpan<GlobSegment> segments, ReadOnlySpan<char> folders)
    {
        var rest = folders;

        for (var index = 0; index < segments.Length; index++)
        {
            if (segments[index].Spans)
                return Descends(segments[(index + 1)..], rest);

            var end = rest.IndexOfAny('/', '\\');

            if (end < 0 || !segments[index].Matches(rest[..end]))
                return false;

            rest = rest[(end + 1)..];
        }

        return rest.IsEmpty;
    }

    private static bool Descends(ReadOnlySpan<GlobSegment> segments, ReadOnlySpan<char> folders)
    {
        if (segments.IsEmpty)
            return true;

        var rest = folders;

        while (!Reaches(segments, rest))
        {
            var end = rest.IndexOfAny('/', '\\');

            if (end < 0)
                return false;

            rest = rest[(end + 1)..];
        }

        return true;
    }

    private static GlobSegment[]? Segments(ReadOnlySpan<char> glob)
    {
        List<GlobSegment> segments = [];

        foreach (var range in glob.Split('/'))
        {
            var text = glob[range];

            if (text is AnyDepth)
                segments.Add(GlobSegment.AnyFolders);
            else if (text.Contains(AnyDepth, StringComparison.Ordinal))
                return null;
            else
                segments.Add(GlobSegment.Of(text));
        }

        if (segments[^1].Spans)
            segments.Add(GlobSegment.AnyName);

        return [.. segments];
    }
}
