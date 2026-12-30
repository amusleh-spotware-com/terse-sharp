using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal static class MarkupFork
{
    public static async Task<Solution> WithAsync(Solution solution, string full, string text, CancellationToken cancellationToken)
    {
        var ids = RazorDocument.IsRazor(full) ? Ids(solution, full) : [];

        if (ids.Length is 0)
            return solution;

        var source = SourceText.From(text, await EncodedFile.EncodingAsync(full, cancellationToken).ConfigureAwait(false));

        return ids.Aggregate(solution, (forked, id) => forked.WithAdditionalDocumentText(id, source));
    }

    public static async Task AdoptAsync(LoadedWorkspace workspace, string full, string text, CancellationToken cancellationToken)
    {
        var held = workspace.Solution;
        var written = await WithAsync(held, full, text, cancellationToken).ConfigureAwait(false);

        if (ReferenceEquals(held, written))
            return;

        await workspace.AdoptAsync(written, cancellationToken).ConfigureAwait(false);
        RazorGeneratedMap.Forget();
    }

    public static Solution Unwritten(Solution held, Solution forked) => forked
        .GetChanges(held)
        .GetProjectChanges()
        .SelectMany(static change => change.GetChangedAdditionalDocuments())
        .Aggregate(forked, (current, id) => held.GetAdditionalDocument(id) is { } document && document.TryGetText(out var text) ? current.WithAdditionalDocumentText(id, text) : current);

    private static DocumentId[] Ids(Solution solution, string full) =>
    [
        .. solution.Projects
            .SelectMany(static project => project.AdditionalDocuments)
            .Where(document => PathBoundary.SameFile(document.FilePath, full))
            .Select(static document => document.Id),
    ];
}
