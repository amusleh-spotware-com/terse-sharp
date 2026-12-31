namespace TerseSharp.Core;

internal static class PairedMarkup
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    public static async Task<TerseError?> RefusalAsync(LoadedWorkspace workspace, SolutionChange change, EditOptions options, CancellationToken cancellationToken)
    {
        foreach (var path in change.Changed.Where(id => ChangedSource.Between(change.Before.GetDocument(id), change.After.GetDocument(id)) is not { IsSame: true }).Select(change.Before.GetDocument).Select(static document => document?.FilePath).OfType<string>())
        {
            if (await AtomicWrite.UnwritableAsync(path, cancellationToken).ConfigureAwait(false) is { } unwritable)
                return unwritable;
        }

        MarkupRevision[] markup = [.. options.Markup ?? []];
        var committed = await LandedAsync(
            workspace,
            markup,
            async () => await workspace.TryApplyAsync(change.After, change.Changed, markup, cancellationToken).ConfigureAwait(false) ? Result.Ok(string.Empty) : Result.Fail<string>(EditGate.Rejection(workspace)),
            cancellationToken).ConfigureAwait(false);

        return committed.IsOk ? null : committed.Error;
    }

    public static async Task<Result<string>> LandedAsync(LoadedWorkspace workspace, MarkupRevision[] markup, Func<Task<Result<string>>> commit, CancellationToken cancellationToken)
    {
        if (markup is not [var revision, .. var rest])
            return await commit().ConfigureAwait(false);

        var settled = false;

        try
        {
            var overtaken = await FileService.StoredIfUnchangedAsync(workspace, revision.Full, revision.Before, revision.After, cancellationToken).ConfigureAwait(false);
            var outcome = overtaken is { } refused ? Result.Fail<string>(refused) : await LandedAsync(workspace, rest, commit, cancellationToken).ConfigureAwait(false);

            settled = overtaken is not null || outcome.IsOk;

            return outcome;
        }
        finally
        {
            if (!settled)
                await RestoredAsync(workspace, revision.Reversed).ConfigureAwait(false);
        }
    }

    public static async Task<string?> MovedAsync(IReadOnlyList<MarkupRevision> markup, CancellationToken cancellationToken)
    {
        foreach (var revision in markup)
        {
            if (!File.Exists(revision.Full) || !string.Equals(await EncodedFile.TextAsync(revision.Full, cancellationToken).ConfigureAwait(false), revision.After, StringComparison.Ordinal))
                return revision.Full;
        }

        return null;
    }

    private static async Task<TerseError?> RestoredAsync(LoadedWorkspace workspace, MarkupRevision reversed)
    {
        using var patience = new CancellationTokenSource(Patience);

        return await FileService.StoredIfUnchangedAsync(workspace, reversed.Full, reversed.Before, reversed.After, patience.Token).ConfigureAwait(false);
    }
}
