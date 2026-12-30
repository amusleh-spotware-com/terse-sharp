using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public static partial class FileService
{
    private static List<PendingWrite> Markup(List<(string Path, Result<BatchEdit> Rewrite)> rewrites) =>
        [.. rewrites.Where(static entry => entry.Rewrite.IsOk).Select(static entry => entry.Rewrite.Value.Write).Where(IsMarkup)];

    private static bool IsMarkup(PendingWrite write) => write.Document is null && RazorDocument.IsRazor(write.Full);

    private static async Task<Solution> WithMarkupAsync(Solution solution, List<PendingWrite> writes, CancellationToken cancellationToken)
    {
        var forked = solution;

        foreach (var write in writes.Where(IsMarkup))
            forked = await MarkupFork.WithAsync(forked, write.Full, write.After, cancellationToken).ConfigureAwait(false);

        return forked;
    }
}
