namespace TerseSharp.Core;

public static class HeldTokens
{
    private const char Separator = ',';

    public static bool AreSeveral(string tokens) => tokens.Contains(Separator, StringComparison.Ordinal);

    public static string[] Split(string tokens) =>
        [.. tokens.Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal)];

    public static string First(string tokens) => Split(tokens) is [var first, ..] ? first : tokens;

    public static bool Joins(RejectedEdit? held) => held is { Tool: "write_text" } or { Tool: "edit_text", Edits.Count: > 0 } or { Layer: not null };

    public static RejectedEdit? Merged(string tokens)
    {
        RejectedEdit[] held = [.. Split(tokens).Select(RejectedEdits.Recall).OfType<RejectedEdit>()];

        return held switch
        {
            [] => null,
            [var only] => only,
            [var first, ..] => first with { Targets = [.. held.SelectMany(static edit => edit.Targets)], Edits = Edits(held) },
        };
    }

    private static FileService.TextEdit[]? Edits(RejectedEdit[] held) =>
        Array.TrueForAll(held, static edit => edit.Edits is not null) ? [.. held.SelectMany(static edit => edit.Edits ?? [])] : null;
}
