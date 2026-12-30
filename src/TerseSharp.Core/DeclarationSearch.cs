using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal sealed class DeclarationSearch(WrittenNames written, SolutionWords words, NamePattern pattern)
{
    private const string TopLevel = "Program";
    private readonly WordSet matched = words.Table.Matching(pattern);

    public bool Covers(Project project) => project.Language is LanguageNames.CSharp
        && !(project.CompilationOptions?.OutputKind is not OutputKind.DynamicallyLinkedLibrary && pattern.Matches(TopLevel));

    public LocatedKey Key(Project[] projects) => new(words, pattern.Text, projects);

    public async Task<LocatedMatches> LocatedAsync(Project project, CancellationToken cancellationToken)
    {
        var naming = await NamingAsync(words.Holding(project.Id, matched).Select(project.GetDocument).OfType<Document>(), cancellationToken).ConfigureAwait(false);

        if (naming is [])
            return LocatedMatches.None;

        var found = await DeclaredAsync(naming, cancellationToken).ConfigureAwait(false);
        var generated = project.TryGetCompilation(out _) ? await GeneratedAsync(project, cancellationToken).ConfigureAwait(false) : [];
        var hidden = await ExplicitAsync(project, generated, cancellationToken).ConfigureAwait(false);

        return new(found, await NamedAsync(generated, cancellationToken).ConfigureAwait(false), hidden)
        {
            IsMatched = true,
            Hidden = project.TryGetCompilation(out var compilation) ? (await ExplicitAsync(project, compilation, generated, cancellationToken).ConfigureAwait(false)).Length : hidden.Length,
            IsUncertain = Array.Exists(found, static match => match.Declaration.Node is BaseNamespaceDeclarationSyntax) || Array.Exists(hidden, IsExplicitlyWanted),
        };
    }

    public async Task<ISymbol[]> BoundAsync(Project project, LocatedMatches located, CancellationToken cancellationToken)
    {
        if (!located.IsMatched || await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
            return [];

        var generated = await GeneratedAsync(project, cancellationToken).ConfigureAwait(false);
        HashSet<ISymbol> found = [];

        foreach (var file in located.Written.Concat(await NamedAsync(generated, cancellationToken).ConfigureAwait(false)).GroupBy(static match => match.Declaration.Node.SyntaxTree))
        {
            var model = compilation.GetSemanticModel(file.Key);

            found.UnionWith(file.SelectMany(match => match.Declaration.Bound(model, cancellationToken)));
        }

        found.UnionWith(await ExplicitAsync(project, compilation, generated, cancellationToken).ConfigureAwait(false));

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

    public async Task<ISymbol[]> ExplicitAsync(Project project, Compilation compilation, Document[]? generated, CancellationToken cancellationToken)
    {
        var members = ExplicitMembers.Known(compilation)
            ?? ExplicitMembers.Of(compilation, await ExplicitAsync(project, generated ?? await GeneratedAsync(project, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false), cancellationToken);

        return Array.FindAll(members, symbol => IsWanted(symbol.Name));
    }

    private static async Task<Document[]> GeneratedAsync(Project project, CancellationToken cancellationToken) =>
        [.. await project.GetSourceGeneratedDocumentsAsync(cancellationToken).ConfigureAwait(false)];

    private async Task<Document[]> NamingAsync(IEnumerable<Document> documents, CancellationToken cancellationToken)
    {
        List<Document> naming = [];

        foreach (var document in documents)
        {
            if (Meets((await written.OfAsync(document, cancellationToken).ConfigureAwait(false)).Ids))
                naming.Add(document);
        }

        return [.. naming];
    }

    private async Task<Located[]> NamedAsync(Document[] documents, CancellationToken cancellationToken) =>
        await DeclaredAsync(await NamingAsync(documents, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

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

    private async Task<WrittenDeclaration[]> ExplicitAsync(Project project, Document[] generated, CancellationToken cancellationToken)
    {
        List<WrittenDeclaration> found = [];

        foreach (var document in words.Explicit(project.Id).Select(project.GetDocument).OfType<Document>().Concat(generated))
            found.AddRange((await written.OfAsync(document, cancellationToken).ConfigureAwait(false)).Explicit);

        return [.. found];
    }

    private bool IsExplicitlyWanted(WrittenDeclaration declaration) => IsWanted(declaration.Name) || pattern.Matches(declaration.Interface + "." + declaration.Name);

    private bool Meets(int[] names) => matched.Meets(names) || (names is [.., var last] && !matched.Knows(last) && Array.Exists(names, id => IsWanted(words.Table[id])));

    private bool IsWanted(string name)
    {
        var id = words.Table.Find(name);

        return id >= 0 && matched.Knows(id) ? matched.Contains(id) : pattern.Matches(name);
    }
}
