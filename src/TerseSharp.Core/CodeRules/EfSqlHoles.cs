using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal enum SqlMode
{
    Plain,
    Quoted,
    LineComment,
    BlockComment,
}

internal readonly record struct SqlHole(InterpolationSyntax Hole, SqlMode Mode, string Before, string After)
{
    private static readonly ImmutableArray<string> KeyEnds = ["ASC", "DESC", "LIMIT", "OFFSET", "FETCH"];

    public bool IsWholeList => Before.AsSpan().TrimEnd() is [.. var head, '('] && EndsInWord(head.TrimEnd(), "IN") && After.AsSpan().TrimStart() is [')', ..];

    public bool IsSortKey => EndsInWord(Before.AsSpan().TrimEnd(), "ORDER BY") && EndsKey(After.AsSpan().TrimStart());

    private static bool EndsInWord(ReadOnlySpan<char> text, string word) =>
        text.EndsWith(word, StringComparison.OrdinalIgnoreCase) && (text.Length == word.Length || !char.IsLetterOrDigit(text[^(word.Length + 1)]));

    private static bool EndsKey(ReadOnlySpan<char> rest)
    {
        if (rest is [] or [',' or ';' or ')', ..])
            return true;

        foreach (var word in KeyEnds)
        {
            if (rest.StartsWith(word, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}

internal static class SqlHoles
{
    public static ImmutableArray<SqlHole> Within(InterpolatedStringExpressionSyntax sql)
    {
        if (sql.Contents.Any(IsForeign))
            return [];

        var found = ImmutableArray.CreateBuilder<SqlHole>(sql.Contents.Count);
        var mode = SqlMode.Plain;

        for (var at = 0; at < sql.Contents.Count; at++)
        {
            if (sql.Contents[at] is InterpolationSyntax hole)
                found.Add(new(hole, mode, TextAt(sql, at - 1), TextAt(sql, at + 1)));
            else
                mode = After(mode, TextAt(sql, at));
        }

        return found.ToImmutable();
    }

    private static bool IsForeign(InterpolatedStringContentSyntax part) =>
        part is InterpolatedStringTextSyntax { TextToken.ValueText: var text } && (text.Contains("$$", StringComparison.Ordinal) || text.Contains("\\'", StringComparison.Ordinal));

    private static string TextAt(InterpolatedStringExpressionSyntax sql, int at) =>
        at >= 0 && at < sql.Contents.Count && sql.Contents[at] is InterpolatedStringTextSyntax text ? text.TextToken.ValueText : "";

    private static SqlMode After(SqlMode mode, ReadOnlySpan<char> text)
    {
        var current = mode;

        for (var at = 0; at < text.Length; at++)
            current = Next(current, text[at..]);

        return current;
    }

    private static SqlMode Next(SqlMode mode, ReadOnlySpan<char> rest) => mode switch
    {
        SqlMode.Plain => Entered(rest),
        SqlMode.Quoted when rest is ['\'', ..] => SqlMode.Plain,
        SqlMode.LineComment when rest is ['\n', ..] => SqlMode.Plain,
        SqlMode.BlockComment when rest is ['*', '/', ..] => SqlMode.Plain,
        _ => mode,
    };

    private static SqlMode Entered(ReadOnlySpan<char> rest) => rest switch
    {
        ['\'', ..] => SqlMode.Quoted,
        ['-', '-', ..] => SqlMode.LineComment,
        ['/', '*', ..] => SqlMode.BlockComment,
        _ => SqlMode.Plain,
    };
}
