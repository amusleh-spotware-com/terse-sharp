using System.Buffers;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static readonly SearchValues<char> Ungroupable = SearchValues.Create("<#`\\");

    private readonly record struct Subshell(string Inner, string Rest);

    private static StageDirectory[]? Directories(string command, string? cwd, int count) =>
        Parenthesized(command) is { } subshell ? Nested(subshell, cwd, count) : Followed(command, cwd, count);

    private static StageDirectory[]? Nested(Subshell subshell, string? cwd, int count)
    {
        var inner = Directories(subshell.Inner, cwd, Stages(subshell.Inner).Length);
        var rest = Directories(subshell.Rest, cwd, Stages(subshell.Rest).Length);

        return inner is not null && rest is not null && inner.Length + rest.Length == count ? [.. inner, .. rest] : null;
    }

    private static StageDirectory[]? Followed(string command, string? cwd, int count)
    {
        if (!Followable(Bodiless(command)))
            return null;

        var walked = Walked(command, cwd);

        if (walked.Count == count)
            return [.. walked.Select(step => step.Directory)];

        var staged = walked.SelectMany(step => Enumerable.Repeat(step.Directory, step.Stages)).ToArray();

        return staged.Length == count ? staged : null;
    }

    private static Subshell? Parenthesized(string command)
    {
        var masked = Masked(command);
        var open = masked.AsSpan().IndexOfAnyExceptWhiteSpace();

        if (open < 0 || masked[open] is not '(' || masked.AsSpan().ContainsAny(Ungroupable))
            return null;

        return Balanced(masked, open) is var close and > 0 && Remainder(command, masked, close + 1) is { } rest
            ? new Subshell(command[(open + 1)..close], rest)
            : null;
    }

    private static int Balanced(string masked, int open)
    {
        var depth = 0;

        for (var index = open; index < masked.Length; index++)
        {
            depth += masked[index] switch { '(' => 1, ')' => -1, _ => 0 };

            if (depth is 0)
                return index;
        }

        return -1;
    }

    private static string? Remainder(string command, string masked, int start)
    {
        const string Merged = "2>&1";

        var rest = command.AsSpan(start).TrimStart(' ');
        var tail = (rest.StartsWith(Merged, StringComparison.Ordinal) ? rest[Merged.Length..] : rest).TrimStart(' ');

        if (tail.IsEmpty)
            return string.Empty;

        var width = Operator(masked.AsSpan(command.Length - tail.Length));
        var next = tail[width..].ToString();

        return width > 0 && (tail[0] is ';' or '\n' || Stays(next)) ? next : null;
    }

    private static bool Stays(string next) => !Relocates(next) || next.AsSpan().TrimStart() is ['(', ..];
}
