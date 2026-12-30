namespace TerseSharp.Server.Tools;

internal static class HeldReplacement
{
    private const int Shown = 60;

    public static string Noted(string answer, IReadOnlyList<FileService.TextEdit> held, FileService.TextEdit[] merged)
    {
        var notes = string.Join('\n', held.Index().Where(entry => IsReplaced(entry.Item, merged[entry.Index])).Select(static entry => Note(entry.Index + 1, entry.Item)));

        return notes.Length > 0 ? TrailingToken.Appended(answer, notes) : answer;
    }

    private static bool IsReplaced(FileService.TextEdit held, FileService.TextEdit merged) =>
        held.OldText is { Length: > 0 } anchor
        && !string.Equals(anchor, merged.OldText, StringComparison.Ordinal)
        && !string.Equals(held.NewText, merged.NewText, StringComparison.Ordinal);

    private static string Note(int number, FileService.TextEdit held)
    {
        var text = held.OldText.AsSpan().Trim();
        var end = text.IndexOfAny('\r', '\n');
        var line = end < 0 ? text : text[..end];

        return string.Create(CultureInfo.InvariantCulture, $"NOTE a passed edit replaced held edit {number} of '{held.Path}', which is not applied: '{line[..Math.Min(line.Length, Shown)]}'");
    }
}
