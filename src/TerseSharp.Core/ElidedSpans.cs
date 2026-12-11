namespace TerseSharp.Core;

internal readonly record struct ElidedSpan(int Start, int End, int Depth, string? Indent);

internal static class ElidedSpans
{
    public static List<ElidedSpan> Located(string text, string head, string tail)
    {
        var last = tail.EndsWith('\n') ? tail[..^1] : tail;
        var exact = Spans(text, head, last, dedented: false);

        return exact.Count > 0 ? exact : Spans(text, head, last, dedented: true);
    }

    private static List<ElidedSpan> Spans(ReadOnlySpan<char> text, ReadOnlySpan<char> head, ReadOnlySpan<char> tail, bool dedented)
    {
        var spans = new List<ElidedSpan>();

        for (var at = 0; at < text.Length; at = SnippetSearch.LineEnd(text, at) + 1)
        {
            if (Opened(text, at, head, dedented) is { End: >= 0 } opened && Reads(opened, at, tail))
                Close(text, opened, tail, spans);
        }

        return spans;
    }

    private static bool Reads(ElidedSpan opened, int at, ReadOnlySpan<char> tail) =>
        opened.Indent is not null || opened.Start == at || SnippetSearch.Lead(tail).Length >= opened.Depth;

    private static ElidedSpan Opened(ReadOnlySpan<char> text, int at, ReadOnlySpan<char> head, bool dedented)
    {
        var split = SnippetSearch.LineEnd(head, 0);
        var end = SnippetSearch.LineEnd(text, at);
        var line = text[at..end].TrimEnd();
        var pad = Pad(line, head[..split].TrimEnd());

        if (pad < (dedented ? 1 : 0))
            return new ElidedSpan(-1, -1, 0, null);

        var indent = dedented ? line[..pad].ToString() : null;
        var close = split < head.Length ? Block(text, end + 1, head[(split + 1)..], indent) : end;

        return new ElidedSpan(dedented ? at : at + pad, close, SnippetSearch.Depth(line), indent);
    }

    private static int Pad(ReadOnlySpan<char> line, ReadOnlySpan<char> first) =>
        line.EndsWith(first, StringComparison.Ordinal) && line[..^first.Length].IsWhiteSpace() ? line.Length - first.Length : -1;

    private static int Bound(ReadOnlySpan<char> text, ElidedSpan opened, ReadOnlySpan<char> tail)
    {
        if (SnippetSearch.Lead(tail).Length + (opened.Indent?.Length ?? 0) <= opened.Depth)
            return text.Length;

        var inside = false;

        for (var at = SnippetSearch.LineEnd(text, opened.Start) + 1; at < text.Length; at = SnippetSearch.LineEnd(text, at) + 1)
        {
            var line = text[at..SnippetSearch.LineEnd(text, at)];

            if (inside && Closes(line, opened.Depth))
                return at + line.Length;

            inside |= !line.IsWhiteSpace() && SnippetSearch.Depth(line) > opened.Depth;
        }

        return text.Length;
    }

    private static bool Closes(ReadOnlySpan<char> line, int depth) =>
        !line.IsWhiteSpace() && SnippetSearch.Depth(line) is var lead && lead <= depth && line[lead] is not ('{' or ')' or '#');

    private static void Close(ReadOnlySpan<char> whole, ElidedSpan opened, ReadOnlySpan<char> tail, List<ElidedSpan> spans)
    {
        var text = whole[..(Bodiless(whole, opened, tail) ? Math.Min(opened.End + 1, whole.Length) : Bound(whole, opened, tail))];
        var floor = opened.Indent?.Length ?? 0;
        var at = opened.End + 1;

        while (at < text.Length && !Leaves(text[at..SnippetSearch.LineEnd(text, at)], floor))
        {
            var end = Block(text, at, tail, opened.Indent);

            if (end >= 0)
            {
                spans.Add(opened with { End = end });
                floor = opened.Depth + 1;
            }

            at = Math.Max(end, SnippetSearch.LineEnd(text, at)) + 1;
        }
    }

    private static bool Leaves(ReadOnlySpan<char> line, int floor) => !line.IsWhiteSpace() && SnippetSearch.Depth(line) < floor;

    private static int Block(ReadOnlySpan<char> text, int at, ReadOnlySpan<char> wanted, ReadOnlySpan<char> indent)
    {
        foreach (var line in wanted.EnumerateLines())
        {
            if (at > text.Length)
                return -1;

            var end = SnippetSearch.LineEnd(text, at);

            if (!Same(text[at..end].TrimEnd(), line.TrimEnd(), indent))
                return -1;

            at = end + 1;
        }

        return at - 1;
    }

    private static bool Same(ReadOnlySpan<char> line, ReadOnlySpan<char> wanted, ReadOnlySpan<char> indent) => wanted.IsEmpty
        ? line.IsEmpty
        : line.StartsWith(indent, StringComparison.Ordinal) && line[indent.Length..].SequenceEqual(wanted);

    private static bool Bodiless(ReadOnlySpan<char> text, ElidedSpan opened, ReadOnlySpan<char> tail) =>
        SnippetSearch.Lead(tail).Length + (opened.Indent?.Length ?? 0) > opened.Depth && Complete(text, opened);

    private static bool Complete(ReadOnlySpan<char> text, ElidedSpan opened)
    {
        var line = text[(text[..opened.End].LastIndexOf('\n') + 1)..opened.End].TrimEnd();

        return SnippetSearch.Depth(line) <= opened.Depth && (line.EndsWith(';') || Braced(line));
    }

    private static bool Braced(ReadOnlySpan<char> line) => line.EndsWith('}') && line.Count('{') is > 0 and var opens && opens == line.Count('}');
}
