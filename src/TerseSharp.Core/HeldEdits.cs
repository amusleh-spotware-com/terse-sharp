namespace TerseSharp.Core;

public static class HeldEdits
{
    private const int Recount = int.MaxValue;

    public static FileService.TextEdit Recounted(FileService.TextEdit edit) => edit.Occurrence > 0 ? edit with { Occurrence = Recount } : edit;

    public static Result<FileService.TextEdit[]> Corrected(string root, IReadOnlyList<FileService.TextEdit> held, FileService.TextEdit direct, IReadOnlyList<FileService.TextEdit> edits)
    {
        var lone = held.Count is 1 && edits.Count is 0;

        if (!lone && Corrects(direct))
            return Refused(string.Create(CultureInfo.InvariantCulture, $"the token holds {held.Count} edit(s), so a top-level correction does not say which one it corrects"));

        var passed = lone ? [direct] : edits;
        var slots = HeldSlots.Matched(root, held, passed);

        if (HeldSlots.Stray(held.Count, passed, slots) is { } stray)
            return Refused(stray);

        var reworded = HeldCreations.Reworded(root, held, passed, slots);

        return reworded is { IsOk: true, Value: { } whole } ? Countable(Merged(held, whole, slots)) : reworded;
    }

    public static IEnumerable<FileService.TextEdit> Landing(string root, IReadOnlyList<FileService.TextEdit> held, IReadOnlyList<FileService.TextEdit> passed) =>
        held.Concat(passed.Zip(HeldSlots.Matched(root, held, passed)).Where(static pair => pair.Second < 0).Select(static pair => pair.First));

    private static Result<FileService.TextEdit[]> Countable(FileService.TextEdit[] edits) =>
        Array.FindIndex(edits, edit => edit.Occurrence is Recount) is var stale and >= 0
            ? Refused(string.Create(CultureInfo.InvariantCulture, $"held edit {stale + 1} picked its match with an occurrence= counted before the other edits landed"))
            : Result.Ok(edits);

    private static Result<FileService.TextEdit[]> Refused(string message) => Result.Fail<FileService.TextEdit[]>(Errors.Invalid(
        message,
        "pass edits=[{oldText or occurrence}, ...] beside retryWith=, one entry per held edit in the order it was held, or path= to name its file; {} keeps one as it is"));

    private static bool Corrects(FileService.TextEdit edit) =>
        edit is { OldText.Length: > 0 } or { NewText: not null } or { Section.Length: > 0 } or { Place.Length: > 0 } or { Occurrence: > 0 } or { ReplaceAll: true };

    private static FileService.TextEdit[] Merged(IReadOnlyList<FileService.TextEdit> held, FileService.TextEdit[] passed, int[] slots)
    {
        FileService.TextEdit[] merged = [.. held, .. passed.Where((_, index) => slots[index] < 0)];

        for (var index = 0; index < slots.Length; index++)
        {
            if (slots[index] is var slot and >= 0)
                merged[slot] = Merged(held[slot], passed[index]);
        }

        return merged;
    }

    private static FileService.TextEdit Merged(FileService.TextEdit held, FileService.TextEdit correction) => Addressed(held, correction) with
    {
        NewText = correction.NewText ?? held.NewText,
        Path = Kept(correction.Path, held.Path),
        Force = held.Force || correction.Force,
    };

    private static FileService.TextEdit Addressed(FileService.TextEdit held, FileService.TextEdit correction) => correction switch
    {
        { OldText.Length: > 0 } => correction,
        { Section.Length: > 0 } => correction with { Place = Kept(correction.Place, held.Place) },
        { Occurrence: > 0 } or { ReplaceAll: true } => held with { Occurrence = correction.Occurrence, ReplaceAll = correction.ReplaceAll },
        _ => held with { Place = Kept(correction.Place, held.Place) },
    };

    private static string? Kept(string? passed, string? held) => passed is { Length: > 0 } ? passed : held;
}
