namespace TerseSharp.Core;

internal static class SectionSpan
{
    public static SnippetMatch Within(string text, string? heading, string? place, int occurrence)
    {
        if (heading is not { Length: > 0 })
            return new SnippetMatch(-1, 0, 0, false);

        var located = DocumentOutline.Resolve(DocumentOutline.Headings(text), heading, occurrence, create: false);

        if (!located.IsOk)
            return new SnippetMatch(-1, 0, 0, false);

        var (keep, resume) = Lines(text, located.Value.Section, place);
        var start = Offset(text, keep);

        return new SnippetMatch(start, Offset(text, resume) - start, 1, false);
    }

    private static (int Keep, int Resume) Lines(ReadOnlySpan<char> text, DocumentSection section, string? place) => place switch
    {
        "prepend" => (section.StartLine, section.StartLine),
        "append" when Content(text, section) is var last => (last, last),
        _ => (section.StartLine - 1, section.EndLine),
    };

    private static int Content(ReadOnlySpan<char> text, DocumentSection section)
    {
        var (last, number) = (section.StartLine, 0);

        foreach (var line in text.EnumerateLines())
        {
            if (++number > section.EndLine)
                break;

            if (number > section.StartLine && !line.IsWhiteSpace())
                last = number;
        }

        return last;
    }

    private static int Offset(ReadOnlySpan<char> text, int line)
    {
        var at = 0;

        for (var index = 0; index < line; index++)
        {
            var next = text[at..].IndexOf('\n');

            if (next < 0)
                return text.Length;

            at += next + 1;
        }

        return at;
    }
}
