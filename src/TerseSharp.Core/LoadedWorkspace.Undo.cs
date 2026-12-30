namespace TerseSharp.Core;

public sealed partial class LoadedWorkspace
{
    public async Task<string> UndoAsync(CancellationToken cancellationToken)
    {
        if (Latest() is not { } entry)
            return NothingToUndo();

        if (await PairedMarkup.MovedAsync(entry.Markup, cancellationToken).ConfigureAwait(false) is { } moved)
        {
            DropSnapshots([moved]);

            return NothingToUndo();
        }

        var undone = await PairedMarkup.LandedAsync(
            this,
            [.. entry.Markup.Select(static revision => revision.Reversed)],
            async () => Judged(entry, await RevertedAsync(entry, cancellationToken).ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);

        return undone is { IsOk: true, Value: { } answer } ? answer : undone.Error?.Message ?? NothingToUndo();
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
