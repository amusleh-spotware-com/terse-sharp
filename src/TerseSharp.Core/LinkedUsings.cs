using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class LinkedUsings
{
    public static async Task<UsingDirectiveSyntax[]> UnneededAsync(Document document, UsingDirectiveSyntax[] unnecessary, CancellationToken cancellationToken)
    {
        if (unnecessary is [])
            return unnecessary;

        var needed = await NeededAsync(document, cancellationToken).ConfigureAwait(false);

        return Array.FindAll(unnecessary, directive => !needed.Contains(directive.ToString()));
    }

    private static async Task<HashSet<string>> NeededAsync(Document document, CancellationToken cancellationToken)
    {
        HashSet<string> needed = [with(StringComparer.Ordinal)];
        var solution = document.Project.Solution;

        foreach (var id in solution.GetDocumentIdsWithFilePath(document.FilePath))
        {
            if (id != document.Id && solution.GetDocument(id) is { } twin)
                needed.UnionWith(await UsedAsync(twin, cancellationToken).ConfigureAwait(false));
        }

        return needed;
    }

    private static async Task<IEnumerable<string>> UsedAsync(Document document, CancellationToken cancellationToken)
    {
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);

        return model is null || root is null
            ? []
            : root.DescendantNodes(static node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
                .OfType<UsingDirectiveSyntax>()
                .Except(FormatService.UnnecessaryUsings(model, root, null, cancellationToken))
                .Select(static directive => directive.ToString());
    }
}
