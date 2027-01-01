namespace TerseSharp.Core;

internal static class SwallowedEdits
{
    public static bool Any(string? original, string text, FileService.TextEdit[] edits) =>
        original is { Length: > 0 } && Array.Exists(edits, edit => !LandedWrites.Same(Replaced(original, edit), Replaced(text, edit)));

    private static ReadOnlySpan<char> Replaced(string text, FileService.TextEdit edit) =>
        Span(text, edit) is { Start: >= 0 } span ? text.AsSpan(span.Start, span.Length) : default;

    private static SnippetMatch Span(string text, FileService.TextEdit edit) => edit switch
    {
        { Section: { Length: > 0 } heading } => SectionSpan.Within(text, heading, edit.Place, edit.Occurrence),
        { OldText: { Length: > 0 } anchor } when SnippetSearch.Find(text, anchor, 1) is { Elided: true } elided => elided,
        _ => new SnippetMatch(-1, 0, 0, false),
    };
}
