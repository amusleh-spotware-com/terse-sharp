namespace TerseSharp.Core;

public sealed class PlannedFiles(string root, Func<FileService.TextEdit, CancellationToken, Task<Result<string>>> read)
{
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
            if (await EditedAsync(new PlannedGroup(held, group.Key, [.. group]), cancellationToken).ConfigureAwait(false) is { } refusal)
                return refusal;
        }

        Settle(held.Layer);

        return null;
    }

    private void Settle(HeldLayer? layer)
    {
        if (layer is null or { IsPlain: true })
            return;

        foreach (var full in files.Keys.ToArray())
            files[full] = files[full] with { Write = layer.Settled(files[full].Write) };
    }

    private TerseError? Whole(RejectedEdit held)
    {
        for (var index = 0; index < held.Targets.Count; index++)
        {
            var path = held.Targets[index];
            var write = new FileService.FileWrite(path, held.Payloads[index], held.Forced?.ElementAtOrDefault(index) ?? false) { Plan = new PlannedOrigin(null, held.Usings, held.Overwrite) };

            if (!files.TryAdd(Full(path), new PlannedFile(write, held.Token)))
                return Misfits.Replaced(held.Token, path, files[Full(path)].Token);
        }

        return null;
    }

    private async Task<TerseError?> EditedAsync(PlannedGroup group, CancellationToken cancellationToken)
    {
        var earlier = files.GetValueOrDefault(group.Full);
        var before = earlier is null ? await read(group.Asked, cancellationToken).ConfigureAwait(false) : Result.Ok(earlier.Write.Content);

        if (before.Error is { } error)
            return group.Creation(error) is { } creation ? Kept(group, creation) : error;

        var text = before.Value ?? string.Empty;
        var pending = Pending(group.Held.Token, text, group.Edits);

        return await MisfitAsync(group, earlier, pending, cancellationToken).ConfigureAwait(false) ?? Applied(group, earlier?.Write ?? group.Opened(text), pending);
    }

    private async Task<TerseError?> MisfitAsync(PlannedGroup group, PlannedFile? earlier, FileService.TextEdit[] pending, CancellationToken cancellationToken)
    {
        var counted = earlier is null ? int.MaxValue : 1;

        if (Array.Exists(pending, edit => edit.Occurrence >= counted))
            return Misfits.Uncounted(group.Held.Token, group.Path);

        return earlier is not null && group.Held.Layer is null && await SwallowsAsync(group, earlier.Write, pending, cancellationToken).ConfigureAwait(false)
            ? Misfits.Swallowed(group.Held.Token, group.Path, earlier)
            : null;
    }

    private async Task<bool> SwallowsAsync(PlannedGroup group, FileService.FileWrite earlier, FileService.TextEdit[] pending, CancellationToken cancellationToken)
    {
        var original = earlier.Plan?.Base ?? (await read(group.Asked, cancellationToken).ConfigureAwait(false)).Value;

        return SwallowedEdits.Any(original, earlier.Content, pending);
    }

    private TerseError? Applied(PlannedGroup group, FileService.FileWrite write, FileService.TextEdit[] pending)
    {
        if (pending is [])
            return null;

        var (after, failed, noted) = FileService.Applied(write.Path, write.Content, pending);

        if (failed.Count > 0)
            return Misfits.Unapplied(group.Held.Token, write.Path, failed);

        if (group.Held.Token is HeldPlan.Passed)
            notes.AddRange(noted);

        return Kept(group, write with { Content = after, Force = write.Force || group.IsForced });
    }

    private TerseError? Kept(PlannedGroup group, FileService.FileWrite write)
    {
        files[group.Full] = new PlannedFile(write with { Plan = write.Plan?.Needing(group.Held.Usings) }, group.Held.Token);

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

    private string Full(string? path) => Path.GetFullPath(path ?? string.Empty, root);
}
