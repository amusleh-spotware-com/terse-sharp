using System.Buffers;
using System.Collections.Immutable;

namespace TerseSharp.Core;

internal ref struct RegexLiterals
{
    private const string IgnoreCase = "(?i)";
    private const int MaxAlternatives = 64;
    private const int MaxDepth = 64;
    private const int MostExpected = 64;

    private static readonly SearchValues<char> FoldsBeyondAscii = SearchValues.Create("iIkKsS");

    private readonly bool ignoreCase;
    private ReadOnlySpan<char> rest;
    private bool lost;
    private int depth;

    private RegexLiterals(ReadOnlySpan<char> pattern, bool ignoreCase)
    {
        rest = pattern;
        this.ignoreCase = ignoreCase;
    }

    private static ImmutableArray<ImmutableArray<string>> Nothing => [[]];

    public static ImmutableArray<ImmutableArray<string>> Of(string pattern)
    {
        var ignoreCase = pattern.StartsWith(IgnoreCase, StringComparison.Ordinal);
        var parser = new RegexLiterals(ignoreCase ? pattern.AsSpan(IgnoreCase.Length) : pattern, ignoreCase);
        var read = parser.Alternation();

        return parser.lost || !parser.rest.IsEmpty ? Nothing : read;
    }

    private ImmutableArray<ImmutableArray<string>> Alternation()
    {
        var branches = Sequence();

        while (!lost && rest is ['|', ..])
        {
            rest = rest[1..];
            branches = branches.AddRange(Sequence());
        }

        return branches.Length > MaxAlternatives ? Nothing : branches;
    }

    private ImmutableArray<ImmutableArray<string>> Sequence()
    {
        var needed = Nothing;
        var run = new LiteralRun(Math.Min(rest.Length, MostExpected));

        while (RegexToken.First(rest) is { Closes: false } token)
        {
            rest = rest[token.Length..];
            needed = token.Piece switch
            {
                RegexPiece.Literal => Extended(run, needed, token.Literal),
                RegexPiece.Gap => Skipped(run.Closed(needed)),
                _ => Both(run.Closed(needed), Group(token.Piece)),
            };
        }

        lost |= RegexToken.First(rest).Piece is RegexPiece.Unknown;

        return run.Closed(needed);
    }

    private ImmutableArray<ImmutableArray<string>> Extended(LiteralRun run, ImmutableArray<ImmutableArray<string>> needed, char literal)
    {
        var repeat = Repeated();
        var stable = IsStable(literal);

        if (stable && !repeat.IsOptional)
            run.Add(literal);

        return stable && repeat.Length is 0 ? needed : run.Closed(needed);
    }

    private ImmutableArray<ImmutableArray<string>> Skipped(ImmutableArray<ImmutableArray<string>> needed)
    {
        Repeated();

        return needed;
    }

    private ImmutableArray<ImmutableArray<string>> Group(RegexPiece opened)
    {
        lost |= ++depth > MaxDepth;

        var inner = lost ? Nothing : Alternation();

        depth--;
        lost |= rest is not [')', ..];

        if (lost)
            return Nothing;

        rest = rest[1..];

        return Repeated().IsOptional || opened is RegexPiece.Lookaround ? Nothing : inner;
    }

    private RegexRepeat Repeated()
    {
        var repeat = RegexRepeat.At(rest);

        rest = rest[repeat.Length..];

        return repeat;
    }

    private readonly bool IsStable(char literal) => ignoreCase
        ? char.IsAscii(literal) && !FoldsBeyondAscii.Contains(literal)
        : !char.IsSurrogate(literal) && literal is not '\uFFFD';

    private static ImmutableArray<ImmutableArray<string>> Both(ImmutableArray<ImmutableArray<string>> left, ImmutableArray<ImmutableArray<string>> right)
    {
        if (left.Length * right.Length > MaxAlternatives)
            return left;

        return [.. left.SelectMany(first => right.Select(second => first.AddRange(second)))];
    }
}
