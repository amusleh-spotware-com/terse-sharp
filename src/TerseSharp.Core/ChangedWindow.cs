namespace TerseSharp.Core;

internal readonly record struct ChangedWindow(string[] Before, string[] After, int Start)
{
    private const int Chunk = 256;

    public static ChangedWindow Of(string before, string after)
    {
        var shared = SharedLines(before, after);
        var first = before.AsSpan(shared.Before);
        var second = after.AsSpan(shared.After);

        return Line(first).SequenceEqual(Line(second))
            ? new(Split(first), Split(second), shared.Lines)
            : Trimmed(first, second, SharedEnd(first, second), shared.Lines);
    }

    public static ChangedWindow Whole(string before, string after) => new(Split(before), Split(after), 0);

    private static ChangedWindow Trimmed(ReadOnlySpan<char> before, ReadOnlySpan<char> after, int shared, int start) => shared is 0
        ? new(Split(before), Split(after), start)
        : new(SplitTerminated(before[..^shared]), SplitTerminated(after[..^shared]), start);

    private static SharedStart SharedLines(ReadOnlySpan<char> before, ReadOnlySpan<char> after)
    {
        var same = before[..before.CommonPrefixLength(after)];
        var start = same.LastIndexOf('\n') + 1;
        var shared = new SharedStart(start, start, same.Count('\n'));

        while (Next(before[shared.Before..], after[shared.After..], shared) is var next && next != shared)
            shared = next;

        return shared;
    }

    private static SharedStart Next(ReadOnlySpan<char> before, ReadOnlySpan<char> after, SharedStart shared) =>
        Terminated(before) is var first and > 0 && Terminated(after) is var second and > 0 && Line(before).SequenceEqual(Line(after))
            ? new(shared.Before + first, shared.After + second, shared.Lines + 1)
            : shared;

    private static int Terminated(ReadOnlySpan<char> text) => text.IndexOf('\n') + 1;

    private static ReadOnlySpan<char> Line(ReadOnlySpan<char> text) => text.IndexOf('\n') switch
    {
        < 0 => text,
        0 => default,
        var end => text[end - 1] is '\r' ? text[..(end - 1)] : text[..end],
    };

    private static int SharedEnd(ReadOnlySpan<char> before, ReadOnlySpan<char> after)
    {
        var shared = CommonSuffixLength(before, after);

        if (StartsALine(before, shared) && StartsALine(after, shared))
            return shared;

        return before[^shared..].IndexOf('\n') is var end and >= 0 ? shared - end - 1 : 0;
    }

    private static bool StartsALine(ReadOnlySpan<char> text, int shared) => shared == text.Length || text[^(shared + 1)] is '\n';

    private static int CommonSuffixLength(ReadOnlySpan<char> before, ReadOnlySpan<char> after)
    {
        var limit = Math.Min(before.Length, after.Length);
        var shared = 0;

        while (shared + Chunk <= limit && before[^(shared + Chunk)..^shared].SequenceEqual(after[^(shared + Chunk)..^shared]))
            shared += Chunk;

        while (shared < limit && before[^(shared + 1)] == after[^(shared + 1)])
            shared++;

        return shared;
    }

    private static string[] SplitTerminated(ReadOnlySpan<char> text) => Split(text, text.Count('\n'));

    private static string[] Split(ReadOnlySpan<char> text) => Split(text, text.Count('\n') + 1);

    private static string[] Split(ReadOnlySpan<char> text, int count)
    {
        var lines = new string[count];
        var remaining = text;

        for (var index = 0; index < lines.Length; index++)
        {
            lines[index] = new string(Line(remaining));
            remaining = remaining[Terminated(remaining)..];
        }

        return lines;
    }

    private readonly record struct SharedStart(int Before, int After, int Lines);
}
