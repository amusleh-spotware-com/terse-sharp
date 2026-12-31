namespace TerseSharp.Core;

internal readonly record struct DiffLines(string[] Before, string[] After, int Skipped)
{
    private const int Step = 1024;

    public static DiffLines Of(string before, string after)
    {
        var start = before.AsSpan(0, before.AsSpan().CommonPrefixLength(after)).LastIndexOf('\n') + 1;

        if (before.Length == after.Length && start + before.AsSpan(start).CommonPrefixLength(after.AsSpan(start)) == before.Length)
            return new([], [], 0);

        return start is 0 || FirstLine(before.AsSpan(start)).SequenceEqual(FirstLine(after.AsSpan(start)))
            ? new(Lines(before), Lines(after), 0)
            : Middle(before.AsSpan(start), after.AsSpan(start), before.AsSpan(0, start).Count('\n'));
    }

    public static string[] Lines(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

    private static DiffLines Middle(ReadOnlySpan<char> before, ReadOnlySpan<char> after, int skipped)
    {
        var same = SameEnd(before, after);
        var line = before[^same..].IndexOf('\n');

        return line < 0
            ? new(Lines(before.ToString()), Lines(after.ToString()), skipped)
            : new(Lines(Ended(before[..^(same - line)])), Lines(Ended(after[..^(same - line)])), skipped);
    }

    private static ReadOnlySpan<char> FirstLine(ReadOnlySpan<char> text) =>
        text.IndexOf('\n') is var end and >= 0 ? text[..(end > 0 && text[end - 1] is '\r' ? end - 1 : end)] : text;

    private static string Ended(ReadOnlySpan<char> text) => (text is [.., '\r'] ? text[..^1] : text).ToString();

    private static int SameEnd(ReadOnlySpan<char> before, ReadOnlySpan<char> after)
    {
        var limit = Math.Min(before.Length, after.Length);
        var same = 0;

        while (same + Step <= limit && before[^(same + Step)..^same].SequenceEqual(after[^(same + Step)..^same]))
            same += Step;

        while (same < limit && before[^(same + 1)] == after[^(same + 1)])
            same++;

        return same;
    }
}
