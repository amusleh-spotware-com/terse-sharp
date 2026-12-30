using System.Buffers;

namespace TerseSharp.Core;

internal enum RegexPiece
{
    End,
    Or,
    Close,
    Unknown,
    Open,
    Lookaround,
    Gap,
    Literal,
}

internal readonly record struct RegexToken(RegexPiece Piece, int Length, char Literal = default)
{
    private const int NameStart = 3;

    private static readonly SearchValues<char> Gaps = SearchValues.Create("dDwWsSnrtfveabBAzZG");

    private static readonly RegexToken Unknown = new(RegexPiece.Unknown, 0);

    public bool Closes => Piece is RegexPiece.End or RegexPiece.Or or RegexPiece.Close or RegexPiece.Unknown;

    public static RegexToken First(ReadOnlySpan<char> rest) => rest switch
    {
        [] => new(RegexPiece.End, 0),
        ['|', ..] => new(RegexPiece.Or, 1),
        [')', ..] => new(RegexPiece.Close, 1),
        ['(', ..] => Group(rest),
        ['[', ..] => Class(rest),
        ['\\', ..] => Escape(rest),
        _ => Single(rest[0]),
    };

    private static RegexToken Single(char value) => value switch
    {
        '.' or '^' or '$' => new(RegexPiece.Gap, 1),
        '*' or '+' or '?' => Unknown,
        _ => new(RegexPiece.Literal, 1, value),
    };

    private static RegexToken Group(ReadOnlySpan<char> rest) => rest switch
    {
        ['(', '?', ':' or '>', ..] => new(RegexPiece.Open, 3),
        ['(', '?', '=' or '!', ..] => new(RegexPiece.Lookaround, 3),
        ['(', '?', '<', '=' or '!', ..] => new(RegexPiece.Lookaround, 4),
        ['(', '?', '<', ..] => Named(rest, '>'),
        ['(', '?', ..] => Unknown,
        _ => new(RegexPiece.Open, 1),
    };

    private static RegexToken Named(ReadOnlySpan<char> rest, char close) =>
        rest[NameStart..].IndexOf(close) is var end and >= 0 ? new(RegexPiece.Open, NameStart + end + 1) : Unknown;

    private static RegexToken Escape(ReadOnlySpan<char> rest) => rest switch
    {
        ['\\', 'p' or 'P', '{', ..] when rest.IndexOf('}') is var end and > 0 => new(RegexPiece.Gap, end + 1),
        ['\\', var escape, ..] when Gaps.Contains(escape) => new(RegexPiece.Gap, 2),
        ['\\', var escape, ..] when IsPunctuation(escape) => new(RegexPiece.Literal, 2, escape),
        _ => Unknown,
    };

    private static bool IsPunctuation(char escape) =>
        !char.IsLetterOrDigit(escape) && escape is not ('_' or '<' or '\'');

    private static RegexToken Class(ReadOnlySpan<char> rest)
    {
        var at = 1 + (rest is ['[', '^', ..] ? 1 : 0);

        at += rest[at..] is [']', ..] ? 1 : 0;

        while (rest[Math.Min(at, rest.Length)..] is [not (']' or '['), ..] left)
            at += left[0] is '\\' ? 2 : 1;

        return rest[Math.Min(at, rest.Length)..] is [']', ..] ? new(RegexPiece.Gap, at + 1) : Unknown;
    }
}
