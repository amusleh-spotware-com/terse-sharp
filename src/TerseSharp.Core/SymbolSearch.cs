using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;

namespace TerseSharp.Core;

public readonly record struct SymbolMatches(IReadOnlyList<ISymbol> Ranked, int Total, bool TotalIsExact, int Withheld, bool Scoped = false)
{
    public int Ungenerated { get; init; }
}

public static partial class SymbolSearch
{
    public static Task<SymbolMatches> FindAsync(
            LoadedWorkspace workspace,
            string query,
            string? kind,
            string? scope,
            int maxResults,
            CancellationToken cancellationToken,
            bool foldTests = false,
            string? inFile = null,
            string? under = null) =>
        FindAsync(workspace, new SymbolSearchRequest(query, kind, scope, maxResults) { FoldTests = foldTests, InFile = inFile, Under = under }, cancellationToken);

    internal static Project[] Scoped(LoadedWorkspace workspace, string? scope) => scope is { Length: > 0 } wanted
        ? [.. workspace.Solution.Projects.Where(project => string.Equals(TestScope.Of(project), wanted, StringComparison.Ordinal))]
        : [.. workspace.Solution.Projects];

    private static SymbolMatches Summarize(Declaration[][] perProject, int declarations, SymbolSearchRequest request)
    {
        var (ceiling, maxResults) = (request.Ceiling, request.MaxResults);
        var window = Distinct(perProject.SelectMany(found => found).Take(ceiling).Select(static found => new Identified(found.Symbol, SymbolId.From(found.Symbol).Value, found.IsTest)));
        var exact = declarations <= ceiling;
        var kept = request.FoldsTests && exact ? [.. window.Where(entry => !entry.IsTest)] : window;
        var production = kept.Length is 0 ? window : kept;

        return production.Length == window.Length
            ? new SymbolMatches(Rank(window, maxResults), exact ? window.Length : declarations, exact, 0)
            : new SymbolMatches(Rank(production, maxResults), production.Length, exact, window.Length - production.Length);
    }

    private static int MatchCount(Declaration[][] perProject)
    {
        var declarations = 0;

        foreach (var project in perProject)
            declarations += project.Length;

        return declarations;
    }

    private static Identified[] Distinct(IEnumerable<Identified> found) =>
    [.. found.DistinctBy(entry => entry.Id, StringComparer.Ordinal)];

    private static ISymbol[] Rank(Identified[] distinct, int maxResults) => [.. distinct
    .OrderBy(entry => entry.IsTest)
    .ThenByDescending(entry => entry.Symbol.DeclaredAccessibility is Accessibility.Public)
    .ThenBy(entry => entry.Symbol.Name.Length)
    .ThenBy(entry => entry.Id, StringComparer.Ordinal)
    .Take(ResultCap.Shown(distinct.Length, maxResults))
    .Select(entry => entry.Symbol)];

    internal readonly record struct Declaration(ISymbol Symbol, bool IsTest);

    private readonly record struct Identified(ISymbol Symbol, string Id, bool IsTest);

    private static (Declaration[][] Matches, bool Scoped) InFile(Declaration[][] perProject, string? inFile)
    {
        if (inFile is not { Length: > 0 })
            return (perProject, false);

        var narrowed = new Declaration[perProject.Length][];
        var declared = false;

        for (var index = 0; index < perProject.Length; index++)
        {
            narrowed[index] = Declared(perProject[index], inFile);
            declared |= narrowed[index].Length > 0;
        }

        return declared ? (narrowed, true) : (perProject, false);
    }

    private static bool DeclaredIn(ISymbol symbol, string path)
    {
        foreach (var reference in symbol.DeclaringSyntaxReferences)
        {
            if (string.Equals(reference.SyntaxTree.FilePath, path, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static Declaration[] Declared(Declaration[] candidates, string path)
    {
        List<Declaration> kept = [with(candidates.Length)];

        foreach (var candidate in candidates)
        {
            if (DeclaredIn(candidate.Symbol, path))
                kept.Add(candidate);
        }

        return [.. kept];
    }

    private static (Declaration[][] Matches, bool Scoped) Narrowed(Declaration[][] perProject, string? inFile, string? under) => under is { Length: > 0 } directory
        ? (Under(perProject, directory), true)
        : InFile(perProject, inFile);

    private static Declaration[][] Under(Declaration[][] perProject, string directory)
    {
        var narrowed = new Declaration[perProject.Length][];

        for (var index = 0; index < perProject.Length; index++)
            narrowed[index] = Array.FindAll(perProject[index], candidate => DeclaredUnder(candidate.Symbol, directory));

        return narrowed;
    }

    private static bool DeclaredUnder(ISymbol symbol, string directory)
    {
        foreach (var reference in symbol.DeclaringSyntaxReferences)
        {
            if (reference.SyntaxTree.FilePath.AsSpan().StartsWith(directory, PathBoundary.Comparison))
                return true;
        }

        return false;
    }
}
