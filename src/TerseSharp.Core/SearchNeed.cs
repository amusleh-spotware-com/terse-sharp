using System.Collections.Immutable;

namespace TerseSharp.Core;

internal readonly record struct SearchNeed(int[][] Alternatives)
{
    public static SearchNeed Of(ImmutableArray<string> patterns, bool regex)
    {
        List<int[]> alternatives = [with(patterns.Length)];

        foreach (var pattern in patterns)
        {
            foreach (var literals in regex ? RegexLiterals.Of(pattern) : [[pattern]])
                alternatives.Add(Trigram.Of(literals));
        }

        return new([.. alternatives]);
    }

    public bool MayMatch(ContentSketch sketch)
    {
        foreach (var trigrams in Alternatives)
        {
            if (sketch.MayHold(trigrams))
                return true;
        }

        return false;
    }
}
