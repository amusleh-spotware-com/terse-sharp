using System.Text;

namespace TerseSharp.Core;

internal static class TrailingBlanks
{
    internal static string? Remedy(string before, string oldText)
    {
        var text = LineEndings.Normalize(before);
        var anchor = LineEndings.Normalize(oldText);

        if (!anchor.Contains('\n', StringComparison.Ordinal))
            return null;

        var stripped = Stripped(text);
        var at = stripped.IndexOf(Stripped(anchor), StringComparison.Ordinal);

        return at < 0 ? null : Named(text, anchor, stripped.AsSpan(0, at).Count('\n'));
    }

    private static string Stripped(ReadOnlySpan<char> text)
    {
        var kept = new StringBuilder(text.Length);

        while (text.IndexOf('\n') is var end and >= 0)
        {
            kept.Append(text[..Filled(text[..end])]).Append('\n');
            text = text[(end + 1)..];
        }

        return kept.Append(text).ToString();
    }

    private static string? Named(ReadOnlySpan<char> text, ReadOnlySpan<char> anchor, int above)
    {
        text = Below(text, above);

        for (var line = 1; anchor.IndexOf('\n') is var end and >= 0; line++)
        {
            var have = Blanks(text[..text.IndexOf('\n')]);
            var sent = Blanks(anchor[..end]);

            if (!have.SequenceEqual(sent))
                return Difference(above + line, have.Length, line, sent.Length);

            text = Below(text, 1);
            anchor = anchor[(end + 1)..];
        }

        return null;
    }

    private static ReadOnlySpan<char> Below(ReadOnlySpan<char> text, int lines)
    {
        for (var skipped = 0; skipped < lines; skipped++)
            text = text[(text.IndexOf('\n') + 1)..];

        return text;
    }

    private static int Filled(ReadOnlySpan<char> line) => line.LastIndexOfAnyExceptWhiteSpace() + 1;

    private static ReadOnlySpan<char> Blanks(ReadOnlySpan<char> line) => line[Filled(line)..];

    private static string Difference(int fileLine, int have, int anchorLine, int sent) => string.Create(
        CultureInfo.InvariantCulture,
        $"it matches once trailing whitespace at line ends is ignored: line {fileLine} of the file ends in {have} trailing whitespace character(s), line {anchorLine} of the anchor in {sent} - end that line as the file does, or anchor on text inside one line");
}
