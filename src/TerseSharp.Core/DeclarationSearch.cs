using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal sealed class DeclarationSearch(WrittenNames written, NamedDocuments documents, NamePattern pattern)
{
    private const string TopLevel = "Program";
    private readonly WordTable table = documents.Table;
    private readonly WordSet matched = NamePattern.IsKnown ? documents.Table.Matching(pattern) : WordSet.Empty;

    public bool Covers(Project project) => NamePattern.IsKnown
        && project.Language is LanguageNames.CSharp
        && !(project.CompilationOptions?.OutputKind is not OutputKind.DynamicallyLinkedLibrary && pattern.Matches(TopLevel));

    public LocatedKey Key(Project[] projects) => new(documents, pattern.Text, projects);

    public async Task<LocatedMatches> LocatedAsync(Project project, CancellationToken cancellationToken)
    {
        var naming = await NamingAsync(documents.Holding(project, matched), cancellationToken).ConfigureAwait(false);

        if (naming is [])
            return LocatedMatches.None;

        var found = await DeclaredAsync(naming, cancellationToken).ConfigureAwait(false);
        var hidden = await ExplicitAsync(project, cancellationToken).ConfigureAwait(false);

        return new(found)
        {
            IsMatched = true,
            Hidden = project.TryGetCompilation(out var compilation) ? (await ExplicitAsync(project, compilation, cancellationToken).ConfigureAwait(false)).Length : hidden.Length,
            IsUncertain = Array.Exists(found, static match => match.Declaration.Node is BaseNamespaceDeclarationSyntax) || Array.Exists(hidden, IsExplicitlyWanted),
        };
    }

    public async Task<ISymbol[]> BoundAsync(Project project, LocatedMatches located, CancellationToken cancellationToken)
    {
        if (!located.IsMatched || await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
            return [];

        HashSet<ISymbol> found = [];

        foreach (var file in located.Found.GroupBy(static match => match.Declaration.Node.SyntaxTree))
        {
            var model = compilation.GetSemanticModel(file.Key);

            found.UnionWith(file.SelectMany(match => match.Declaration.Bound(model, cancellationToken)));
        }

        found.UnionWith(await ExplicitAsync(project, compilation, cancellationToken).ConfigureAwait(false));

        return [.. found.Where(pattern.Within)];
    }

    public async Task<ISymbol[]> OrderedAsync(Project project, CancellationToken cancellationToken) =>
        await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is { } compilation
            ? [.. compilation.GetSymbolsWithName(IsWanted, SymbolFilter.All, cancellationToken).Where(pattern.Within)]
            : [];

    public async Task<ISymbol[]> FirstAsync(Project project, int limit, CancellationToken cancellationToken)
    {
        if (await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
            return [];

        var left = limit;

        return [.. compilation.GetSymbolsWithName(name => left > 0 && IsWanted(name) && left-- > 0, SymbolFilter.All, cancellationToken).Where(pattern.Within)];
    }

    public async Task<ISymbol[]> ExplicitAsync(Project project, Compilation compilation, CancellationToken cancellationToken) =>
        Array.FindAll(await ExplicitMembers.OfAsync(compilation, documents.Explicit(project), cancellationToken).ConfigureAwait(false), symbol => IsWanted(symbol.Name));

    private async Task<Document[]> NamingAsync(IEnumerable<Document> holding, CancellationToken cancellationToken)
    {
        List<Document> naming = [];

        foreach (var document in holding)
        {
            if (Meets((await written.OfAsync(document, cancellationToken).ConfigureAwait(false)).Ids))
                naming.Add(document);
        }

        return [.. naming];
    }

    private async Task<Located[]> DeclaredAsync(Document[] naming, CancellationToken cancellationToken)
    {
        var walk = new DeclarationWalk(IsWanted);
        List<Located> found = [with(naming.Length)];

        foreach (var document in naming)
        {
            if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
                continue;

            foreach (var declaration in walk.In(root))
            {
                if (!declaration.IsExplicit)
                    found.Add(new(document, declaration));
            }
        }

        return [.. found];
    }

    private async Task<ExplicitName[]> ExplicitAsync(Project project, CancellationToken cancellationToken)
    {
        List<ExplicitName> found = [];

        foreach (var document in documents.Explicit(project))
            found.AddRange((await written.OfAsync(document, cancellationToken).ConfigureAwait(false)).Explicit);

        return [.. found];
    }

    private bool IsExplicitlyWanted(ExplicitName declaration) => IsWanted(declaration.Name) || pattern.Matches(declaration.Interface + "." + declaration.Name);

    private bool Meets(int[] names) => matched.Meets(names) || (names is [.., var last] && !matched.Knows(last) && Array.Exists(names, id => IsWanted(table[id])));

    private bool IsWanted(string name)
    {
        var id = table.Find(name);

        return id >= 0 && matched.Knows(id) ? matched.Contains(id) : pattern.Matches(name);
    }
}
