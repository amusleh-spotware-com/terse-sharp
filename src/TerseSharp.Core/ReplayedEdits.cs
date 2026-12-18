namespace TerseSharp.Core;

public sealed record ReplayedEdits(FileService.TextEdit[] Pending, string[] Applied)
{
    public static async Task<ReplayedEdits> SplitAsync(string root, IReadOnlyList<FileService.TextEdit> held, CancellationToken cancellationToken)
    {
        List<FileService.TextEdit> pending = [with(held.Count)];
        List<string> applied = [];

        for (var index = 0; index < held.Count; index++)
        {
            if (await LandedAsync(root, held[index], cancellationToken).ConfigureAwait(false))
                applied.Add(Skipped(index, held[index].Path ?? string.Empty));
            else
                pending.Add(held[index]);
        }

        return new ReplayedEdits([.. pending], [.. applied]);
    }

    public static bool Expands(FileService.TextEdit edit) => edit switch
    {
        { Section.Length: > 0 } or { ReplaceAll: true } or { Occurrence: > 0 } => false,
        { OldText: { Length: > 0 } old, NewText: { Length: > 0 } added } => added.Contains(old, StringComparison.Ordinal),
        _ => false,
    };

    public static bool Holds(string text, string newText) =>
        text.Contains(newText, StringComparison.Ordinal)
        || (newText.Contains('\n', StringComparison.Ordinal) && text.Contains(newText.ReplaceLineEndings("\r\n"), StringComparison.Ordinal));

    private static async Task<bool> LandedAsync(string root, FileService.TextEdit edit, CancellationToken cancellationToken)
    {
        if (!Expands(edit) || Readable(root, edit.Path) is not { } full)
            return false;

        return Landed(await File.ReadAllTextAsync(full, cancellationToken).ConfigureAwait(false), edit);
    }

    private static string? Readable(string root, string? path) =>
        path is { Length: > 0 } ? Existing(root, Path.GetFullPath(path, root)) : null;

    private static string? Existing(string root, string full) =>
        PathBoundary.Contains(root, full) && File.Exists(full) ? full : null;

    private static string Skipped(int index, string path) => string.Create(
        CultureInfo.InvariantCulture,
        $"NOTE held edit {index + 1} skipped: {path} already holds its newText, which contains its oldText - it landed after the token was issued; send it again without retryWith= to apply it a second time");

    public static bool Landed(string text, FileService.TextEdit edit)
    {
        var normalized = text.ReplaceLineEndings("\n").AsSpan();
        var added = edit.NewText!.ReplaceLineEndings("\n").AsSpan();
        var old = edit.OldText!.ReplaceLineEndings("\n").AsSpan();
        var landed = normalized.Count(added);

        return landed > 0 && normalized.Count(old) == landed * added.Count(old);
    }
}
