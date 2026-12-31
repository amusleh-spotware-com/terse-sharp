using System.Text;

namespace TerseSharp.Core;

internal static class ResxTemplate
{
    public static string Of(ResxDocument document)
    {
        var text = document.Text;
        var kept = new StringBuilder();
        var from = 0;

        foreach (var entry in document.Entries)
        {
            var start = entry.LineStart(text);

            if (start < from)
                return OneByOne(document);

            kept.Append(text, from, start - from);
            from = EndOfLine(text, entry.End);
        }

        return kept.Append(text, from, text.Length - from).ToString();
    }

    internal static string OneByOne(ResxDocument document)
    {
        var text = document.Text;

        foreach (var entry in document.Entries.OrderByDescending(static entry => entry.Start))
            text = text.Remove(entry.LineStart(text), EndOfLine(text, entry.End) - entry.LineStart(text));

        return text;
    }

    public static int EndOfLine(string text, int offset)
    {
        var end = text.IndexOf('\n', Math.Min(offset, text.Length - 1));

        return end < 0 ? text.Length : end + 1;
    }
}
