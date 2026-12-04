namespace TerseSharp.Core;

public static class HeldEdits
{
    private const int Recount = int.MaxValue;

    public static FileService.TextEdit Recounted(FileService.TextEdit edit) => edit.Occurrence > 0 ? edit with { Occurrence = Recount } : edit;

    public static Result<FileService.TextEdit[]> Corrected(IReadOnlyList<FileService.TextEdit> held, FileService.TextEdit direct, IReadOnlyList<FileService.TextEdit> edits)
    {
        var lone = held.Count is 1 && edits.Count is 0;

        if (!lone && Corrects(direct))
            return Refused(string.Create(CultureInfo.InvariantCulture, $"the token holds {held.Count} edit(s), so a top-level correction does not say which one it corrects"));

        return edits.Count > held.Count
            ? Refused(string.Create(CultureInfo.InvariantCulture, $"edits= carried {edits.Count} corrections and the token holds {held.Count} edit(s)"))
            : Countable(Merged(held, lone ? [direct] : edits));
    }

    private static Result<FileService.TextEdit[]> Countable(FileService.TextEdit[] edits) =>
        Array.FindIndex(edits, edit => edit.Occurrence is Recount) is var stale and >= 0
            ? Refused(string.Create(CultureInfo.InvariantCulture, $"held edit {stale + 1} picked its match with an occurrence= counted before the other edits landed"))
            : Result.Ok(edits);

    private static Result<FileService.TextEdit[]> Refused(string message) => Result.Fail<FileService.TextEdit[]>(Errors.Invalid(
        message,
        "pass edits=[{oldText or occurrence}, ...] beside retryWith=, one entry per held edit in the order it was held; {} keeps one as it is"));

    private static bool Corrects(FileService.TextEdit edit) =>
        edit is { OldText.Length: > 0 } or { NewText.Length: > 0 } or { Section.Length: > 0 } or { Place.Length: > 0 } or { Occurrence: > 0 } or { ReplaceAll: true };

    private static FileService.TextEdit[] Merged(IReadOnlyList<FileService.TextEdit> held, IReadOnlyList<FileService.TextEdit> corrections) =>
        [.. held.Select((edit, index) => index < corrections.Count ? Merged(edit, corrections[index]) : edit)];

    private static FileService.TextEdit Merged(FileService.TextEdit held, FileService.TextEdit correction) => Addressed(held, correction) with
    {
        NewText = Kept(correction.NewText, held.NewText),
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
