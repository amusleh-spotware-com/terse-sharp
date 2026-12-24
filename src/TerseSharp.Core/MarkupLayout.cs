using System.Text;

namespace TerseSharp.Core;

internal static class MarkupLayout
{
    private const string DefaultUnit = "  ";

    public static int TagEnd(string text, int start)
    {
        var quote = '\0';

        for (var index = start; index < text.Length; index++)
        {
            var character = text[index];

            if (quote != '\0')
                quote = character == quote ? '\0' : quote;
            else if (character is '"' or '\'')
                quote = character;
            else if (character is '>')
                return index + 1;
        }

        return text.Length;
    }

    public static string Removed(string text, int start, int end)
    {
        if (!StartsLine(text, start) || LineBreakAfter(text, end) is not { } lineBreak)
            return text.Remove(start, end - start);

        var from = LineStart(text, start);

        return text.Remove(from, lineBreak + 1 - from);
    }

    public static string Before(string text, int start, string markup)
    {
        var indent = Indent(text, start);
        var block = Block(markup, indent, NewLine(text));

        return StartsLine(text, start)
            ? text.Insert(LineStart(text, start), block + NewLine(text))
            : text.Insert(start, NewLine(text) + block + NewLine(text) + indent);
    }

    public static string After(string text, int start, int end, string markup) =>
        Below(text, end, Block(markup, Indent(text, start), NewLine(text)), Indent(text, start));

    public static string First(in ParentElement parent, string markup)
    {
        var text = parent.Text;
        var indent = ChildIndent(parent);
        var following = text.AsSpan(parent.ContentStart..parent.ContentEnd).IsWhiteSpace() ? Indent(text, parent.Start) : indent;

        return Below(text, parent.ContentStart, Block(markup, indent, NewLine(text)), following);
    }

    public static string Last(in ParentElement parent, string markup)
    {
        var text = parent.Text;
        var newLine = NewLine(text);
        var block = Block(markup, ChildIndent(parent), newLine);

        return StartsLine(text, parent.ContentEnd)
            ? text.Insert(LineStart(text, parent.ContentEnd), block + newLine)
            : text.Insert(parent.ContentEnd, newLine + block + newLine + Indent(text, parent.Start));
    }

    public static string WithAttribute(string tag, int end, string attribute)
    {
        var lineStart = LineStart(tag, end);
        var line = tag.AsSpan(lineStart..end);
        var quote = line.IndexOfAny('"', '\'');
        var alone = lineStart > 0 && quote >= 0 && line.Count(line[quote]) is 2;
        var separator = alone ? string.Concat(NewLine(tag), Indent(tag, end)) : " ";

        return tag.Insert(end, separator + attribute);
    }

    private static string Below(string text, int at, string block, string following)
    {
        var newLine = NewLine(text);

        return LineBreakAfter(text, at) is { } lineBreak
            ? text.Insert(lineBreak + 1, block + newLine)
            : text.Insert(at, newLine + block + newLine + following);
    }

    private static string ChildIndent(in ParentElement parent)
    {
        var text = parent.Text;

        for (var at = text.IndexOf('<', parent.ContentStart); at >= 0 && at < parent.ContentEnd; at = text.IndexOf('<', at + 1))
        {
            if (StartsLine(text, at))
                return Indent(text, at);
        }

        return Indent(text, parent.Start) + Unit(text);
    }

    private static string Unit(string text)
    {
        foreach (var line in text.AsSpan().EnumerateLines())
        {
            var depth = Depth(line);

            if (depth > 0 && depth < line.Length && line[depth] is '<')
                return line[..depth].ToString();
        }

        return DefaultUnit;
    }

    private static string Block(string markup, string indent, string newLine)
    {
        var lines = markup.AsSpan().Trim("\r\n").TrimEnd().ToString().Split('\n');
        var shift = Shift(lines, indent.Length);
        var block = new StringBuilder(markup.Length + (lines.Length * (indent.Length + newLine.Length)));

        foreach (var line in lines)
        {
            var written = line.AsSpan(Math.Min(shift, Depth(line))).TrimEnd();

            if (block.Length > 0)
                block.Append(newLine);

            if (!written.IsEmpty)
                block.Append(indent).Append(written);
        }

        return block.ToString();
    }

    private static int Shift(string[] lines, int depth)
    {
        var first = Depth(lines[0]);

        return lines switch
        {
            _ when first > 0 => first,
            [_, .., var last] when last.AsSpan().TrimStart().StartsWith("</", StringComparison.Ordinal) => Depth(last),
            [var opening, var next, ..] when Depth(next) == depth + opening.IndexOf(' ', StringComparison.Ordinal) + 1 => depth,
            _ => 0,
        };
    }

    private static int Depth(ReadOnlySpan<char> line) =>
        line.IndexOfAnyExceptWhiteSpace() is var first and >= 0 ? first : line.Length;

    private static bool StartsLine(string text, int at) => text.AsSpan(LineStart(text, at)..at).IsWhiteSpace();

    private static int LineStart(ReadOnlySpan<char> text, int at) => text[..at].LastIndexOf('\n') + 1;

    private static string Indent(string text, int at)
    {
        var line = text.AsSpan(LineStart(text, at)..at);

        return line[..Depth(line)].ToString();
    }

    private static int? LineBreakAfter(string text, int at) =>
        text.IndexOf('\n', at) is var lineBreak and >= 0 && text.AsSpan(at..lineBreak).IsWhiteSpace() ? lineBreak : null;

    private static string NewLine(string text) => text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

    internal readonly record struct ParentElement(string Text, int Start, int ContentStart, int ContentEnd)
    {
        public ParentElement Trimmed() => Text.AsSpan(ContentStart..ContentEnd) is var content && content.IsWhiteSpace() && !content.Contains('\n')
            ? this with { Text = Text.Remove(ContentStart, content.Length), ContentEnd = ContentStart }
            : this;
    }
}
