namespace TerseSharp.Core;

public sealed partial class LoadedWorkspace
{
    public async Task<string> UndoAsync(CancellationToken cancellationToken)
    {
        if (Latest() is not { } entry)
            return NothingToUndo();

        if ((await PairedMarkup.MovedAsync(entry.Markup, cancellationToken).ConfigureAwait(false) ?? await CreatedFile.MovedAsync(entry.Created, cancellationToken).ConfigureAwait(false)) is { } moved)
        {
            DropSnapshots([moved]);

            return NothingToUndo();
        }

        var restored = await CreatedFile.RestoredAsync(Root, entry.Created, PutBack, cancellationToken).ConfigureAwait(false);
        var undone = await PairedMarkup.LandedAsync(
            this,
            [.. entry.Markup.Select(static revision => revision.Reversed)],
            async () => Judged(entry, await RevertedAsync(entry, cancellationToken).ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);

        return undone is { IsOk: true, Value: { } answer }
            ? answer + restored + await RetiredAsync(entry, cancellationToken).ConfigureAwait(false)
            : undone.Error?.Message ?? NothingToUndo();
    }

    private void PutBack(string path)
    {
        lock (historyGate)
            writes.Wrote([path]);

        Sync.Settled(path);
    }

    private async Task<string> RetiredAsync(HistoryEntry entry, CancellationToken cancellationToken)
    {
        if (entry.Created.Count is 0)
            return string.Empty;

        var told = await CreatedFile.RetiredAsync(Root, entry.Created, cancellationToken).ConfigureAwait(false);

        lock (historyGate)
            Solution = CreatedFile.Without(Solution, entry.Created);

        Sync.Bumped(ChangeKind.Files);

        return told;
    }

    private string NothingToUndo() => dropped is null ? "nothing to undo" : "nothing to undo - " + dropped;

    private HistoryEntry? Latest()
    {
        lock (historyGate)
            return history is [.., var latest] ? latest : null;
    }

    private Result<string> Judged(HistoryEntry entry, string answer)
    {
        lock (historyGate)
            return history.Exists(held => ReferenceEquals(held, entry)) ? Result.Fail<string>(Errors.EditConflict(answer)) : Result.Ok(answer);
    }
}
