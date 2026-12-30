using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Formatting;

namespace TerseSharp.Core;

internal static class SortedImports
{
    private const string SystemFirst = "dotnet_sort_system_directives_first";
    private const string Separated = "dotnet_separate_import_directive_groups";

    public static async Task<Solution> InAsync(Solution solution, IReadOnlyList<DocumentId> documents, CancellationToken cancellationToken)
    {
        var sorted = solution;

        foreach (var id in documents)
        {
            if (sorted.GetDocument(id) is { } document && await IsAskedAsync(document, cancellationToken).ConfigureAwait(false))
                sorted = await SortedAsync(document, cancellationToken).ConfigureAwait(false);
        }

        return sorted;
    }

    private static async Task<bool> IsAskedAsync(Document document, CancellationToken cancellationToken) =>
        await document.GetSyntaxTreeAsync(cancellationToken).ConfigureAwait(false) is { } tree
        && IsAsked(document.Project.AnalyzerOptions.AnalyzerConfigOptionsProvider.GetOptions(tree));

    private static bool IsAsked(AnalyzerConfigOptions options) => options.TryGetValue(SystemFirst, out _) || options.TryGetValue(Separated, out _);

    private static async Task<Solution> SortedAsync(Document document, CancellationToken cancellationToken)
    {
        var organized = await Formatter.OrganizeImportsAsync(document, cancellationToken).ConfigureAwait(false);
        var before = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var after = await organized.GetTextAsync(cancellationToken).ConfigureAwait(false);

        return after.ContentEquals(before) ? document.Project.Solution : document.Project.Solution.WithDocumentText(document.Id, after);
    }
}
