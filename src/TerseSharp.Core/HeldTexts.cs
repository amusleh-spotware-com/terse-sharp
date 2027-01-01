namespace TerseSharp.Core;

public static class HeldTexts
{
    public static Result<RejectedEdit> Edited(RejectedEdit held, IReadOnlyList<FileService.TextEdit> edits)
    {
        int[] aims = [.. edits.Select(edit => Aim(held, edit.Path))];

        if (Array.IndexOf(aims, -1) is >= 0 and var stray)
            return Refused(held, stray, edits[stray].Path);

        var payloads = new string[held.Payloads.Count];

        for (var at = 0; at < payloads.Length; at++)
        {
            var text = FileService.Reworded(held.Targets[at], held.Payloads[at], Aimed(edits, aims, at));

            if (text.Error is { } error)
                return Result.Fail<RejectedEdit>(error);

            payloads[at] = text.Value ?? string.Empty;
        }

        return Result.Ok(held with { Payloads = payloads });
    }

    public static bool Strays(RejectedEdit held, IReadOnlyList<FileService.TextEdit> edits) =>
        edits.Any(edit => edit.Path is { Length: > 0 } path && Aim(held, path) < 0);

    private static FileService.TextEdit[] Aimed(IReadOnlyList<FileService.TextEdit> edits, int[] aims, int at) =>
        [.. edits.Where((_, index) => aims[index] == at)];

    private static int Aim(RejectedEdit held, string? path) => (path, held.Targets.Count) switch
    {
        ({ Length: > 0 } named, _) => Index(held, Full(held.Root, named)),
        (_, 1) => 0,
        _ => -1,
    };

    private static int Index(RejectedEdit held, string full) =>
        Array.FindIndex<string>([.. held.Targets], target => PathBoundary.Comparer.Equals(Full(held.Root, target), full));

    private static string Full(string root, string path) => root.Length is 0 ? path : Path.GetFullPath(path, root);

    private static Result<RejectedEdit> Refused(RejectedEdit held, int stray, string? path) => Result.Fail<RejectedEdit>(Errors.Invalid(
        path is { Length: > 0 }
            ? string.Create(CultureInfo.InvariantCulture, $"edits[{stray}] names {path}, which the token does not hold")
            : string.Create(CultureInfo.InvariantCulture, $"edits[{stray}] carries no path and the token holds {held.Targets.Count} files"),
        $"give every entry the path of a held file - {string.Join(", ", held.Targets)} - and add any other file with write_text files= beside the token"));
}
