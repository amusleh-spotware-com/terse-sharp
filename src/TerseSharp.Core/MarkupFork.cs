using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal static class MarkupFork
{
    public static async Task<Solution> WithAsync(Solution solution, string full, string text, CancellationToken cancellationToken)
    {
        if (!RazorDocument.IsRazor(full))
            return solution;

        var source = SourceText.From(text, await EncodedFile.EncodingAsync(full, cancellationToken).ConfigureAwait(false));

        return Ids(solution, full) is { Length: > 0 } ids
            ? ids.Aggregate(solution, (forked, id) => forked.WithAdditionalDocumentText(id, source))
            : MarkupBirth.ForFile(solution, full, source).Aggregate(solution, static (forked, birth) => birth.AddedTo(forked));
    }

    public static bool Holds(Solution solution, string full) => Ids(solution, full).Length > 0;

    public static async Task<bool> AdoptAsync(LoadedWorkspace workspace, string full, string text, CancellationToken cancellationToken) =>
        RazorDocument.IsRazor(full) && Taken(workspace, full, SourceText.From(text, await EncodedFile.EncodingAsync(full, cancellationToken).ConfigureAwait(false)));

    public static async Task<bool> RefreshAsync(LoadedWorkspace workspace, string full, CancellationToken cancellationToken)
    {
        var text = await EncodedFile.SourceAsync(full, cancellationToken).ConfigureAwait(false);
        var solution = workspace.Solution;

        return (Ids(solution, full) is { Length: > 0 } ids && Array.TrueForAll(ids, id => Reads(solution, id, text))) || Taken(workspace, full, text);
    }

    private static bool Taken(LoadedWorkspace workspace, string full, SourceText text)
    {
        if (!Holds(workspace.Solution, full))
            workspace.Bear(MarkupBirth.ForFile(workspace.Solution, full, text));

        var ids = Ids(workspace.Solution, full);

        if (ids.Length is 0)
            return false;

        workspace.Adopt(ids, text);
        RazorGeneratedMap.Forget();

        return true;
    }

    public static Solution Unwritten(Solution held, Solution forked) => forked
        .GetChanges(held)
        .GetProjectChanges()
        .SelectMany(static change => change.GetChangedAdditionalDocuments())
        .Aggregate(forked, (current, id) => held.GetAdditionalDocument(id) is { } document && document.TryGetText(out var text) && !Reads(current, id, text) ? current.WithAdditionalDocumentText(id, text) : current);

    private static bool Reads(Solution solution, DocumentId id, SourceText text) =>
        solution.GetAdditionalDocument(id) is { } document && document.TryGetText(out var held) && held.ContentEquals(text);

    private static DocumentId[] Ids(Solution solution, string full) =>
    [
        .. solution.Projects
            .SelectMany(static project => project.AdditionalDocuments)
            .Where(document => PathBoundary.SameFile(document.FilePath, full))
            .Select(static document => document.Id),
    ];
}
