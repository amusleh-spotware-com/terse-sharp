using System.Buffers;

namespace TerseSharp.Core;

internal static class SectionSplice
{
    private const string Append = "append";
    private const string Prepend = "prepend";

    private static readonly SearchValues<char> Breaks = SearchValues.Create("\r\n\f\u0085\u2028\u2029");

    public static string Written(string before, SectionTarget target, string newText, string? place)
    {
        var ending = LineEndings.Dominant(before);
        var text = IsUniform(before, ending) ? before : before.ReplaceLineEndings(ending);
        var added = LineEndings.Adopt(newText, ending);
        var spot = Placed(text, ending, target.Section, target.Created is null ? place : Append);
        var tail = spot.Resume > text.Length ? default : text.AsSpan(spot.Resume - ending.Length);

        return string.Concat(
            text.AsSpan(0, Math.Min(spot.Keep, text.Length)),
            Lead(spot.Keep > text.Length, target.Created, IsHeaded(added, ending, place), ending),
            added,
            tail);
    }

    private static string Lead(bool isPastEnd, string? created, bool isHeaded, string ending) => (isPastEnd ? ending : string.Empty) + (created, isHeaded) switch
    {
        ({ } heading, _) => ending + heading + ending + ending,
        (_, true) => ending,
        _ => string.Empty,
    };

    private static bool IsHeaded(ReadOnlySpan<char> added, string ending, string? place) =>
        place is Append && DocumentOutline.IsHeading(added.IndexOf(ending) is var end and >= 0 ? added[..end] : added);

    private static Spot Placed(ReadOnlySpan<char> text, string ending, DocumentSection section, string? place)
    {
        if (place is Prepend)
            return new(StartOf(text, ending, section.StartLine), StartOf(text, ending, section.StartLine));

        if (place is not Append)
            return new(StartOf(text, ending, section.StartLine - 1), StartOf(text, ending, section.EndLine));

        var end = AfterTheLastWrittenLine(text, ending, section);

        return new(end, end);
    }

    private static int AfterTheLastWrittenLine(ReadOnlySpan<char> text, string ending, DocumentSection section)
    {
        var end = StartOf(text, ending, section.EndLine);

        for (var line = section.EndLine; line > section.StartLine; line--)
        {
            var start = text[..(end - ending.Length)].LastIndexOf(ending) is var found and >= 0 ? found + ending.Length : 0;

            if (!text[start..(end - ending.Length)].IsWhiteSpace())
                break;

            end = start;
        }

        return end;
    }

    private static int StartOf(ReadOnlySpan<char> text, string ending, int line)
    {
        var start = 0;

        for (var passed = 0; passed < line; passed++)
        {
            var end = text[start..].IndexOf(ending);

            if (end < 0)
                return text.Length + ending.Length;

            start += end + ending.Length;
        }

        return start;
    }

    private static bool IsUniform(ReadOnlySpan<char> text, string ending)
    {
        var remaining = text;

        while (remaining.IndexOfAny(Breaks) is var at and >= 0)
        {
            if (!remaining[at..].StartsWith(ending))
                return false;

            remaining = remaining[(at + ending.Length)..];
        }

        return true;
    }

    private readonly record struct Spot(int Keep, int Resume);
}
