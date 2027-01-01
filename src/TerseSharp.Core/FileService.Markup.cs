using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public static partial class FileService
{
    private static List<PendingWrite> Markup(List<(string Path, Result<BatchEdit> Rewrite)> rewrites) =>
        [.. rewrites.Where(static entry => entry.Rewrite.IsOk).Select(static entry => entry.Rewrite.Value.Write).Where(IsMarkup)];

    private static bool IsMarkup(PendingWrite write) => write.Document is null && RazorDocument.IsRazor(write.Full);

    private static bool IsPaired(Solution solution, PendingWrite write) =>
        IsMarkup(write) && !string.Equals(write.Before, write.After, StringComparison.Ordinal) && MarkupFork.Holds(solution, write.Full);

    private static MarkupRevision[] Paired(Solution solution, List<PendingWrite> writes) =>
        [.. writes.Where(write => IsPaired(solution, write)).Select(static write => new MarkupRevision(write.Full, write.Before, write.After))];

    private static async Task<TerseError?> UnpairedAsync(LoadedWorkspace workspace, PendingWrite write, CancellationToken cancellationToken)
    {
        if (write.Gated && IsPaired(workspace.Solution, write))
            return null;

        try
        {
            return await StoredIfUnchangedAsync(workspace, write.Full, write.Before, write.After, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failed) when (ExpectedFailure.IsOfAWrite(failed))
        {
            return ExpectedFailure.Described(failed);
        }
    }

    private static async Task<Solution> WithMarkupAsync(Solution solution, List<PendingWrite> writes, CancellationToken cancellationToken)
    {
        var forked = solution;

        foreach (var write in writes.Where(IsMarkup))
            forked = await MarkupFork.WithAsync(forked, write.Full, write.After, cancellationToken).ConfigureAwait(false);

        return forked;
    }
}
