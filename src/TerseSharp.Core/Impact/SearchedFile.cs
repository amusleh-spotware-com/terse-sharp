using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal readonly record struct SearchedFile(ProjectId Project, Document? Document, SyntaxTree? Generated)
{
    public static async Task<SearchedFile[]> NamingAsync(EditedProject project, WantedWords wanted, CancellationToken cancellationToken)
    {
        if (project.After.Language is not LanguageNames.CSharp)
            return [];

        var documents = await ImpactWords.Of(project.After.Solution).NamingAsync(project.After, wanted, cancellationToken).ConfigureAwait(false);
        var generated = await GeneratedSources.GeneratesAsync(project.Before, cancellationToken).ConfigureAwait(false)
            ? await GeneratedSources.NamingAsync(project.Before, wanted, cancellationToken).ConfigureAwait(false)
            : [];

        return
        [
            .. documents.Select(project.After.GetDocument).OfType<Document>().Select(static document => new SearchedFile(document.Project.Id, document, Generated: null)),
            .. generated.Select(tree => new SearchedFile(project.After.Id, Document: null, tree)),
        ];
    }

    public static async Task<List<SyntaxNode>> RootsAsync(EditedProject[] projects, WantedWords wanted, CancellationToken cancellationToken)
    {
        List<SyntaxNode> roots = [];

        foreach (var project in projects)
        {
            foreach (var file in await NamingAsync(project, wanted, cancellationToken).ConfigureAwait(false))
            {
                if (await file.RootAsync(cancellationToken).ConfigureAwait(false) is { } root)
                    roots.Add(root);
            }
        }

        return roots;
    }

    public async Task<SyntaxNode?> RootAsync(CancellationToken cancellationToken) => (Document, Generated) switch
    {
        ({ } document, _) => await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false),
        (_, { } tree) => await tree.GetRootAsync(cancellationToken).ConfigureAwait(false),
        _ => null,
    };
}
