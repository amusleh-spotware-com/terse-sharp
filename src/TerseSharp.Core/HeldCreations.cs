namespace TerseSharp.Core;

internal static class HeldCreations
{
    public static bool Takes(string root, FileService.TextEdit held, FileService.TextEdit passed) => Rewords(passed) && IsNewFile(root, held);

    public static Result<FileService.TextEdit[]> Reworded(string root, IReadOnlyList<FileService.TextEdit> held, IReadOnlyList<FileService.TextEdit> passed, int[] slots)
    {
        FileService.TextEdit[] whole = [.. passed];

        foreach (var slot in slots.Where((slot, index) => slot >= 0 && Takes(root, held[slot], passed[index])).Distinct())
        {
            int[] claims = [.. Enumerable.Range(0, slots.Length).Where(index => slots[index] == slot)];
            var text = Text(held[slot], [.. claims.Select(index => passed[index])]);

            if (text.Error is { } error)
                return Result.Fail<FileService.TextEdit[]>(error);

            foreach (var claim in claims)
                whole[claim] = new FileService.TextEdit(NewText: text.Value, Path: held[slot].Path, Force: passed[claim].Force);
        }

        return Result.Ok(whole);
    }

    private static bool Rewords(FileService.TextEdit edit) => edit is { OldText.Length: > 0 } or { Section.Length: > 0 };

    private static bool IsNewFile(string root, FileService.TextEdit held) =>
        FileService.Creates(held) && held.Path is { Length: > 0 } path && IsAbsent(HeldSlots.Full(root, path));

    private static bool IsAbsent(string full) => !Path.Exists(full);

    private static Result<string> Text(FileService.TextEdit held, FileService.TextEdit[] claims) => FileService.Reworded(
        held.Path ?? string.Empty,
        claims.LastOrDefault(static edit => !Rewords(edit)).NewText ?? held.NewText ?? string.Empty,
        Array.FindAll(claims, Rewords));
}
