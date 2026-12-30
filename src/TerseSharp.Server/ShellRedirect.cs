namespace TerseSharp.Server;

internal readonly record struct ShellRedirect(string Target, bool Stdout)
{
    public static List<ShellRedirect> Read(string segment)
    {
        List<ShellRedirect> found = [];
        var bare = segment.Contains('>') ? Unquoted(segment) : [];

        for (var at = bare.IndexOf('>'); at >= 0; at = Next(bare, at))
        {
            if (Aimed(segment, at) is { Length: > 0 } target)
                found.Add(new ShellRedirect(target, IsStdout(segment.AsSpan(0, at))));
        }

        return found;
    }

    private static int Next(ReadOnlySpan<char> bare, int at)
    {
        var after = at + (bare[(at + 1)..] is ['>', ..] ? 2 : 1);
        var next = bare[after..].IndexOf('>');

        return next < 0 ? -1 : after + next;
    }

    private static ReadOnlySpan<char> Unquoted(string segment)
    {
        var bare = segment.ToCharArray();
        var quote = '\0';

        for (var index = 0; index < bare.Length; index++)
        {
            var escaped = bare[index] is '\\' && quote is not '\'';

            quote = escaped ? quote : ShellWord.Toggled(quote, bare[index]);
            bare[index] = quote is '\0' ? bare[index] : 'x';
            index += escaped ? Hidden(bare, index + 1) : 0;
        }

        return bare;
    }

    private static int Hidden(Span<char> bare, int index)
    {
        if (index < bare.Length)
            bare[index] = 'x';

        return 1;
    }

    private static string? Aimed(string segment, int at) =>
        Opening(segment.AsSpan(at + 1)) is >= 0 and var start ? ShellWord.Read(segment, at + 1 + start) : null;

    private static int Opening(ReadOnlySpan<char> rest)
    {
        var width = rest is ['>' or '|' or '&' or ToolGuard.Clobber or ToolGuard.BothStreams, ..] ? 1 : 0;

        if (rest is ['(', ..] or ['&', (>= '0' and <= '9') or '-', ..])
            return -1;

        return rest[width..].IndexOfAnyExcept(' ', '\t') is var blank and >= 0 ? width + blank : -1;
    }

    private static bool IsStdout(ReadOnlySpan<char> before)
    {
        var stop = before.LastIndexOfAnyExceptInRange('0', '9');

        if (stop >= 0 && !char.IsWhiteSpace(before[stop]))
            return true;

        return before[(stop + 1)..] is "" or "1";
    }
}
