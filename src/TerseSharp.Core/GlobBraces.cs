namespace TerseSharp.Core;

internal static class GlobBraces
{
    private const int MaxAlternatives = 64;
    private const int MaxDepth = 16;

    public static List<string>? Expanded(string glob)
    {
        if (!glob.Contains('{', StringComparison.Ordinal))
            return [glob];

        return Fragment(glob, 0);
    }

    private static List<string>? Fragment(ReadOnlySpan<char> glob, int depth)
    {
        List<string> built = [string.Empty];
        var rest = glob;

        while (!rest.IsEmpty)
        {
            var open = rest.IndexOf('{');
            var literal = open < 0 ? rest : rest[..open];

            if (Joined(built, [new string(literal)]) is not { } extended)
                return null;

            built = extended;

            if (open < 0)
                break;

            var close = FileGlob.Closing(rest[open..]);

            if (close < 0 || depth == MaxDepth || Alternatives(rest.Slice(open + 1, close - 1), depth + 1) is not { } inner || Joined(built, inner) is not { } joined)
                return null;

            built = joined;
            rest = rest[(open + close + 1)..];
        }

        return built;
    }

    private static List<string>? Alternatives(ReadOnlySpan<char> body, int depth)
    {
        List<string> all = [];
        var rest = body;

        while (true)
        {
            var cut = FileGlob.Separator(rest);

            if (Fragment(cut < 0 ? rest : rest[..cut], depth) is not { } one)
                return null;

            all.AddRange(one);

            if (cut < 0)
                return all;

            rest = rest[(cut + 1)..];
        }
    }

    private static List<string>? Joined(List<string> heads, List<string> tails)
    {
        if (heads.Count * tails.Count > MaxAlternatives)
            return null;

        List<string> joined = [with(heads.Count * tails.Count)];

        foreach (var head in heads)
        {
            foreach (var tail in tails)
            {
                if (IsMerging(head, tail))
                    return null;

                joined.Add(head + tail);
            }
        }

        return joined;
    }

    private static bool IsMerging(ReadOnlySpan<char> head, ReadOnlySpan<char> tail) =>
        (head is [.., '*'] && tail is ['*', ..]) || (head is [.., '*', '*'] && tail is ['/', ..]);
}
