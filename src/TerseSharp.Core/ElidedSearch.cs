namespace TerseSharp.Core;

internal static class ElidedSearch
{
    public static SnippetMatch Find(string haystack, string needle, int occurrence)
    {
        if (Halves(needle) is not var (head, tail))
            return default;

        var text = LineEndings.Normalize(haystack);
        var found = Matched(text, ElidedSpans.Located(text, head, tail), tail.EndsWith('\n'), occurrence);

        return found.Start < 0 || ReferenceEquals(text, haystack)
            ? found
            : SnippetSearch.Mapped(haystack, found) with { Indent = found.Indent };
    }

    public static (string Head, string Tail)? Halves(string needle)
    {
        var value = LineEndings.Normalize(needle);
        var (start, end) = Gap(value);

        return start <= 0 || value.AsSpan(0, start).IsWhiteSpace() || value.AsSpan(end).IsWhiteSpace()
            ? null
            : (value[..(start - 1)], value[(end + 1)..]);
    }

    public static IReadOnlyList<string> Sites(string haystack, string needle, int maxResults)
    {
        if (Halves(needle) is not var (head, tail))
            return [];

        var text = LineEndings.Normalize(haystack);

        return [.. ElidedSpans.Located(text, head, tail).Take(maxResults).Select((span, index) => string.Create(CultureInfo.InvariantCulture, $"  occurrence={index + 1}  lines {Line(text, span.Start)}-{Line(text, span.End)}"))];
    }

    private static int Line(ReadOnlySpan<char> text, int at) => text[..at].Count('\n') + 1;

    private static (int Start, int End) Gap(ReadOnlySpan<char> value)
    {
        var (gap, at) = ((Start: -1, End: -1), 0);

        while (at < value.Length)
        {
            var end = SnippetSearch.LineEnd(value, at);

            if (value[at..end].Trim() is "...")
                gap = gap.Start < 0 ? (at, end) : (0, 0);

            at = end + 1;
        }

        return gap;
    }

    private static SnippetMatch Matched(ReadOnlySpan<char> text, List<ElidedSpan> spans, bool trailing, int occurrence)
    {
        if (occurrence > spans.Count)
            return new SnippetMatch(-1, 0, spans.Count, false);

        var span = spans[occurrence - 1];

        return new SnippetMatch(span.Start, SnippetSearch.Closed(text, span.End, trailing) - span.Start, spans.Count, false) { Indent = span.Indent };
    }

    public static bool Literal(ReadOnlySpan<char> path)
    {
        var extension = Path.GetExtension(path);

        foreach (var literal in LiteralExtensions)
        {
            if (extension.Equals(literal, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    public static TerseError? Stub(string before, string? oldText, int occurrence) =>
        oldText is { Length: > 0 } && Halves(oldText) is not null && SnippetSearch.Find(before, oldText, Math.Max(occurrence, 1)) is { Elided: true }
            ? Errors.Invalid(
                "oldText matched 0 times, expected exactly 1 - in a .py, .pyi, .yml or .yaml file a line of only ... is content, so it stands for itself, not for the lines between",
                "copy the lines as they read now from read_text, or write the anchor out in full")
            : null;

    private static readonly string[] LiteralExtensions = [".py", ".pyi", ".yml", ".yaml"];
}
