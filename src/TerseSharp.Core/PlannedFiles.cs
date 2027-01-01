namespace TerseSharp.Core;

public sealed class PlannedFiles(string root, Func<FileService.TextEdit, CancellationToken, Task<Result<string>>> read)
{
    private const string Again = "every token is still held: correct the one named - alone, with dryRun=true, which prints a new token - or correct edits=, or leave it out, and send the list again";

    private readonly Dictionary<string, PlannedFile> files = [with(PathBoundary.Comparer)];

    private readonly List<string> notes = [];

    public FileService.FileWrite[] Writes() => [.. files.Values.Select(static file => file.Write)];

    public string[] Notes() => [.. notes];

    public async Task<TerseError?> AddAsync(RejectedEdit held, CancellationToken cancellationToken)
    {
        if (held.Edits is not { } edits)
            return Whole(held);

        foreach (var group in edits.GroupBy(edit => Full(edit.Path), PathBoundary.Comparer))
        {
            if (await EditedAsync(held.Token, group.Key, [.. group], cancellationToken).ConfigureAwait(false) is { } refusal)
                return refusal;
        }

        return null;
    }

    private TerseError? Whole(RejectedEdit held)
    {
        for (var index = 0; index < held.Targets.Count; index++)
        {
            var path = held.Targets[index];
            var file = new FileService.FileWrite(path, held.Payloads[index], held.Forced is { } forced && index < forced.Count && forced[index]);

            if (!files.TryAdd(Full(path), new PlannedFile(file, held.Token)))
            {
                return Errors.Invalid(
                    $"{held.Token} replaces {path} whole, and {files[Full(path)].Token} already changes that file",
                    $"send {held.Token} first, because later tokens apply to the text the earlier ones make, or leave one of the two out");
            }
        }

        return null;
    }

    private async Task<TerseError?> EditedAsync(string token, string full, FileService.TextEdit[] edits, CancellationToken cancellationToken)
    {
        var earlier = files.GetValueOrDefault(full);
        var forced = Array.Exists(edits, static edit => edit.Force);
        var before = earlier is null ? await read(edits[0] with { Force = forced }, cancellationToken).ConfigureAwait(false) : Result.Ok(earlier.Write.Content);

        if (before.Error is { } error)
            return IsCreation(error, edits) ? Kept(full, new PlannedFile(new FileService.FileWrite(edits[0].Path ?? full, edits[0].NewText ?? string.Empty, forced), token)) : error;

        var text = before.Value ?? string.Empty;
        var pending = Pending(token, text, edits);
        var write = earlier?.Write ?? new FileService.FileWrite(edits[0].Path ?? full, text, Base: text);

        return Array.Exists(pending, edit => edit.Occurrence is int.MaxValue || (edit.Occurrence > 0 && earlier is not null))
            ? Uncounted(token, write.Path)
            : Applied(token, full, write with { Force = write.Force || forced }, pending);
    }

    private TerseError? Applied(string token, string full, FileService.FileWrite write, FileService.TextEdit[] pending)
    {
        if (pending is [])
            return null;

        var (after, failed) = FileService.Applied(write.Path, write.Content, pending);

        return failed.Count is 0
            ? Kept(full, new PlannedFile(write with { Content = after }, token))
            : Errors.Invalid($"nothing was written, because {token} does not apply to '{write.Path}': {string.Join("; ", failed)}", Again);
    }

    private TerseError? Kept(string full, PlannedFile file)
    {
        files[full] = file;

        return null;
    }

    private FileService.TextEdit[] Pending(string token, string text, FileService.TextEdit[] edits)
    {
        if (token is HeldPlan.Passed)
            return edits;

        var landed = Array.FindAll(edits, edit => IsLanded(text, edit));
        notes.AddRange(landed.Select(edit => $"NOTE an edit of {token} was skipped: {edit.Path} already holds its newText, which contains its oldText - send it again without retryWith= to apply it a second time"));

        return landed is [] ? edits : Array.FindAll(edits, edit => !IsLanded(text, edit));
    }

    private static bool IsLanded(string text, FileService.TextEdit edit) => ReplayedEdits.Expands(edit) && ReplayedEdits.Landed(text, edit);

    private static bool IsCreation(TerseError error, FileService.TextEdit[] edits) =>
        error.Code is TerseErrorCode.DocumentNotFound && edits is [var only] && FileService.Creates(only);

    private static TerseError Uncounted(string token, string path) => Errors.Invalid(
        $"{token} picks its match in {path} with an occurrence= counted before the other edits changed that file",
        "send that edit with an oldText that matches once, or land its token alone");

    private string Full(string? path) => Path.GetFullPath(path ?? string.Empty, root);
}
