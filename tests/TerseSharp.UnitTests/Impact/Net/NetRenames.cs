using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Rename;

namespace TerseSharp.UnitTests.Impact.Net;

internal readonly record struct NetRename(ISymbol Symbol, string Name);

internal static class NetRenames
{
    public static Document[] Authored(Solution solution) =>
        [.. solution.Projects.SelectMany(static project => project.Documents).Where(static document => document.FilePath?.Contains("Fill", StringComparison.Ordinal) is false)];

    public static async Task<ISymbol[]> DeclaredAsync(Document document, CancellationToken cancellationToken)
    {
        if (await document.GetSyntaxRootAsync(cancellationToken) is not { } root || await document.GetSemanticModelAsync(cancellationToken) is not { } model)
            return [];

        return
        [
            .. root.DescendantNodes()
                .Where(static node => node is MethodDeclarationSyntax or PropertyDeclarationSyntax or BaseTypeDeclarationSyntax or VariableDeclaratorSyntax { Parent.Parent: FieldDeclarationSyntax })
                .Select(node => model.GetDeclaredSymbol(node, cancellationToken))
                .OfType<ISymbol>(),
        ];
    }

    public static Solution Ungenerated(Solution solution) => solution.ProjectIds.Aggregate(solution, static (current, id) => current.WithProjectAnalyzerReferences(id, []));

    public static async Task<Solution> RenamedAsync(Solution solution, Solution ungenerated, NetRename rename, CancellationToken cancellationToken)
    {
        var renamed = await Renamer.RenameSymbolAsync(ungenerated, rename.Symbol, new SymbolRenameOptions(), rename.Name, cancellationToken);
        var edited = solution;

        foreach (var id in renamed.GetChanges(ungenerated).GetProjectChanges().SelectMany(static moved => moved.GetChangedDocuments()))
            edited = edited.WithDocumentText(id, await renamed.GetDocument(id)!.GetTextAsync(cancellationToken));

        return edited;
    }
}
