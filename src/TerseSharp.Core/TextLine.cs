using System.Buffers;

namespace TerseSharp.Core;

internal ref struct TextLine(ReadOnlySpan<char> text)
{
    private static readonly SearchValues<char> Breaks = SearchValues.Create("\r\n");

    private readonly ReadOnlySpan<char> text = text;
    private int start;
    private int end;

    public int Number { get; private set; } = 1;

    public readonly ReadOnlySpan<char> Text => text[start..end];

    public void MoveTo(int at)
    {
        var previous = start;

        start = text[..at].LastIndexOfAny(Breaks) + 1;
        end = text[at..].IndexOfAny(Breaks) is var next and >= 0 ? at + next : text.Length;
        Number += BreaksIn(text[previous..start]);
    }

    public readonly int After(string wanted) =>
        text[end..].IndexOf(wanted, StringComparison.Ordinal) is var next and >= 0 ? end + next : -1;

    public readonly int After(SearchValues<string> wanted) =>
        text[end..].IndexOfAny(wanted) is var next and >= 0 ? end + next : -1;

    private static int BreaksIn(ReadOnlySpan<char> skipped)
    {
        var breaks = skipped.Count('\n');

        for (var rest = skipped; rest.IndexOf('\r') is var at and >= 0; rest = rest[(at + 1)..])
            breaks += at + 1 < rest.Length && rest[at + 1] is '\n' ? 0 : 1;

        return breaks;
    }
}
