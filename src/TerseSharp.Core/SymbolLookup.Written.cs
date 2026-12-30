using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public static partial class SymbolLookup
{
    private static readonly LookupBounds Bounds = new(SearchCap, NameCap);

    internal static async Task<string?> FileOfAsync(LoadedWorkspace workspace, SymbolQuery query, CancellationToken cancellationToken)
    {
        if (await TypesAsync(workspace, query.ContainingType, cancellationToken).ConfigureAwait(false) is { Length: > 0 } types && Only(types, type => Members(type.Declaration.Node, query.Member)) is { } declaring)
            return declaring;

        return await NamedInAsync(workspace, query.Member, query.ContainingType, cancellationToken).ConfigureAwait(false) is { IsSaturated: false } named
            ? Only(named.Exact, static found => [found.Declaration])
            : null;
    }

    private static string? Only(Located[] found, Func<Located, IEnumerable<WrittenDeclaration>> declared)
    {
        var places = found
            .SelectMany(entry => declared(entry).Select(declaration => (entry.Document.FilePath, declaration.Node.SpanStart, entry.Document.Project.AssemblyName)))
            .Distinct()
            .Take(2)
            .ToArray();

        return places is [var only] ? only.FilePath : null;
    }

    private static List<WrittenDeclaration> Members(SyntaxNode type, string name) =>
        DeclarationWalk.Within(type, declared => string.Equals(declared, name, StringComparison.Ordinal));

    private static async Task<Project[]> DeclaringAsync(LoadedWorkspace workspace, string[] names, CancellationToken cancellationToken)
    {
        Project[] projects = [.. workspace.Solution.Projects];
        var documents = await workspace.Indexes.Generated.ReadAsync(workspace.Solution, projects, cancellationToken).ConfigureAwait(false);
        var naming = new ExactName(workspace.Indexes.Words.Written, documents, names);
        var isDeclaring = new bool[projects.Length];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, projects.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) => isDeclaring[index] = await naming.IsInAsync(projects[index], token).ConfigureAwait(false)).ConfigureAwait(false);

        return [.. projects.Where((_, index) => isDeclaring[index])];
    }

    private static async Task<WrittenMatches> WrittenAsync(LoadedWorkspace workspace, SymbolQuery query, CancellationToken cancellationToken)
    {
        if (await WrittenInTypeAsync(workspace, query, cancellationToken).ConfigureAwait(false) is [var member])
            return new([member], false);

        return await NamedInAsync(workspace, query.Member, query.ContainingType, cancellationToken).ConfigureAwait(false) switch
        {
            null => default,
            { IsSaturated: true } => new(null, query.ContainingType is null),
            var named => new(Ranked((await BoundAsync(named.Exact, cancellationToken).ConfigureAwait(false)).Where(entry => SymbolReference.Matches(entry.Symbol, query))), false),
        };
    }

    private static async Task<NamedDeclarations?> NamedInAsync(LoadedWorkspace workspace, string name, string? qualifier, CancellationToken cancellationToken) =>
        SyntaxFacts.IsValidIdentifier(name)
            ? await WrittenLookup.OfAsync(workspace, new(name, qualifier), Bounds, cancellationToken).ConfigureAwait(false)
            : null;

    private static async Task<Located[]?> TypesAsync(LoadedWorkspace workspace, string? qualifier, CancellationToken cancellationToken)
    {
        if (qualifier is not { Length: > 0 })
            return null;

        var dot = qualifier.LastIndexOf('.');
        var named = await NamedInAsync(workspace, qualifier[(dot + 1)..], dot < 0 ? null : qualifier[..dot], cancellationToken).ConfigureAwait(false);

        return named is { IsSaturated: false } ? Array.FindAll(named.Exact, static found => WrittenShape.IsType(found.Declaration.Node)) : null;
    }

    private static async Task<ISymbol[]> WrittenInTypeAsync(LoadedWorkspace workspace, SymbolQuery query, CancellationToken cancellationToken) =>
        await TypesAsync(workspace, query.ContainingType, cancellationToken).ConfigureAwait(false) is { Length: > 0 } types
            ? Declared([.. Ranked(await BoundAsync(types, cancellationToken).ConfigureAwait(false)).OfType<INamedTypeSymbol>()], query)
            : [];

    private static ISymbol[] Ranked(IEnumerable<Bound> found) =>
    [
        .. found
            .DistinctBy(static entry => entry.Id, StringComparer.Ordinal)
            .OrderBy(static entry => entry.IsTest)
            .ThenByDescending(static entry => entry.Symbol.DeclaredAccessibility is Accessibility.Public)
            .ThenBy(static entry => entry.Id, StringComparer.Ordinal)
            .Select(static entry => entry.Symbol)
            .DistinctBy(Describe, StringComparer.Ordinal),
    ];

    private static async Task<Bound[]> BoundAsync(Located[] found, CancellationToken cancellationToken)
    {
        var bound = new Bound[found.Length][];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, found.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) => bound[index] = await BoundAsync(found[index], token).ConfigureAwait(false)).ConfigureAwait(false);

        return [.. bound.SelectMany(static symbols => symbols)];
    }

    private static async Task<Bound[]> BoundAsync(Located found, CancellationToken cancellationToken)
    {
        var tree = found.Declaration.Node.SyntaxTree;
        var project = found.Document.Project;

        return await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is { } compilation && compilation.ContainsSyntaxTree(tree)
            ? [.. found.Declaration.Bound(compilation.GetSemanticModel(tree), cancellationToken).Select(symbol => new Bound(symbol, SymbolId.From(symbol).Value, TestScope.IsTest(project)))]
            : [];
    }

    private readonly record struct Bound(ISymbol Symbol, string Id, bool IsTest);

    private readonly record struct WrittenMatches(ISymbol[]? Symbols, bool IsSaturated);
}
