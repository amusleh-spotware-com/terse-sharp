namespace TerseSharp.Core;

internal readonly record struct RegexRepeat(int Length, bool IsOptional)
{
    public static RegexRepeat At(ReadOnlySpan<char> rest)
    {
        var greedy = Greedy(rest);

        return greedy.Length > 0 && rest[greedy.Length..] is ['?', ..] ? greedy with { Length = greedy.Length + 1 } : greedy;
    }

    private static RegexRepeat Greedy(ReadOnlySpan<char> rest) => rest switch
    {
        ['*' or '?', ..] => new(1, true),
        ['+', ..] => new(1, false),
        ['{', ..] when rest.IndexOf('}') is var close and > 1 => Counted(rest[1..close]),
        _ => default,
    };

    private static RegexRepeat Counted(ReadOnlySpan<char> body)
    {
        var comma = body.IndexOf(',');
        var fewest = comma < 0 ? body : body[..comma];
        var most = comma < 0 ? [] : body[(comma + 1)..];

        return fewest.IsEmpty || fewest.ContainsAnyExceptInRange('0', '9') || most.ContainsAnyExceptInRange('0', '9')
            ? default
            : new(body.Length + 2, fewest.TrimStart('0').IsEmpty);
    }
}
