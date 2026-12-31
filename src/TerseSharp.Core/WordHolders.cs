using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class WordHolders
{
    public static async ValueTask<Document[]> OfAsync(LoadedWorkspace workspace, Solution solution, string[] words, CancellationToken cancellationToken)
    {
        var written = await workspace.Indexes.Words.OfAsync(solution, cancellationToken).ConfigureAwait(false);
        var wanted = written.Table.Named(words);

        return [.. solution.Projects.SelectMany(project => Ordered(project, written.Holding(project.Id, wanted)))];
    }

    private static IEnumerable<Document> Ordered(Project project, DocumentId[] holding) => holding switch
    {
        [] => [],
        [var only] => project.GetDocument(only) is { } document ? [document] : [],
        _ => InListingOrder(project, [.. holding]),
    };

    private static IEnumerable<Document> InListingOrder(Project project, HashSet<DocumentId> holding) =>
        project.DocumentIds.Where(holding.Contains).Select(project.GetDocument).OfType<Document>();
}
