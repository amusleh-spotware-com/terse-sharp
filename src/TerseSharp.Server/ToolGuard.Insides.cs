using System.Buffers;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const int MaxParentheses = 4;

    private static readonly SearchValues<string> Substitutions = SearchValues.Create(["$(", "`", "<(", ">("], StringComparison.Ordinal);

    private static GuardWeight InsideWeight(string segment, string? cwd)
    {
        if (!segment.AsSpan().ContainsAny(Substitutions))
            return GuardWeight.Plain;

        return Deepest(segment) > MaxParentheses
            ? GuardWeight.Firm
            : Insides(segment).Select(inside => Graded(inside, cwd)).DefaultIfEmpty(GuardWeight.Plain).Min();
    }

    private static GuardWeight Graded(string inside, string? cwd) =>
        OnBash(Unsheltered(inside), cwd, 1) is { Denied: true, Weight: var weight } ? weight : InsideWeight(inside, cwd);

    private static int Deepest(string segment)
    {
        var (depth, deepest) = (0, 0);

        foreach (var current in segment)
        {
            depth += current switch { '(' => 1, ')' => -1, _ => 0 };
            deepest = Math.Max(depth, deepest);
        }

        return deepest;
    }

    private static List<string> Insides(string segment)
    {
        List<string> insides = [];
        var quote = '\0';

        for (var index = 0; index < segment.Length; index++)
        {
            if (Opener(segment.AsSpan(index), quote) is > 0 and var width)
            {
                var end = Shut(segment, index + width, segment[index] is '`');

                insides.Add(segment[(index + width)..end]);
                index = end;
            }
            else
            {
                quote = Quote(quote, segment[index]);
            }
        }

        return insides;
    }

    private static int Opener(ReadOnlySpan<char> rest, char quote) => rest switch
    {
        _ when quote is '\'' => 0,
        ['$', '(', ..] => 2,
        ['<' or '>', '(', ..] when quote is '\0' => 2,
        ['`', ..] => 1,
        _ => 0,
    };

    private static int Shut(string segment, int start, bool ticked)
    {
        if (ticked)
            return segment.IndexOf('`', start) is >= 0 and var tick ? tick : segment.Length;

        var (depth, quote) = (1, '\0');

        for (var index = start; index < segment.Length; index++)
        {
            quote = Quote(quote, segment[index]);
            depth += quote is '\0' ? segment[index] switch { '(' => 1, ')' => -1, _ => 0 } : 0;

            if (depth is 0)
                return index;
        }

        return segment.Length;
    }
}
