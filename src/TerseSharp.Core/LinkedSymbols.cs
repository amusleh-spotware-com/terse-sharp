using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class LinkedSymbols
{
    public static async Task<ISymbol[]> FindAsync(Solution solution, ISymbol symbol, CancellationToken cancellationToken)
    {
        if (solution.GetProject(symbol.ContainingAssembly, cancellationToken) is not { } declaring || symbol.GetDocumentationCommentId() is not { Length: > 0 } id)
            return [symbol];

        List<ISymbol> found = [symbol];

        foreach (var project in Projects(solution, declaring, symbol).Where(project => project.Id != declaring.Id))
        {
            if (await DeclaredAsync(project, id, cancellationToken).ConfigureAwait(false) is { } twin)
                found.Add(twin);
        }

        return [.. found];
    }

    public static IEnumerable<Project> Projects(Solution solution, Project declaring, ISymbol symbol)
    {
        var sharing = symbol.DeclaringSyntaxReferences
            .SelectMany(reference => solution.GetDocumentIdsWithFilePath(reference.SyntaxTree.FilePath))
            .Select(static id => id.ProjectId)
            .ToHashSet();

        return solution.Projects.Where(project => sharing.Contains(project.Id) || SameProjectFile(project, declaring));
    }

    public static Project[] Reached(Solution solution, ISymbol symbol) =>
        !SymbolDerivation.IsJoined(symbol) && Dependents(solution, symbol) is { Length: > 0 } dependents ? dependents : [.. solution.Projects];

    public static Project[] Calling(Solution solution, ISymbol symbol)
    {
        Project[][] calling = [.. MemberContracts.Of(symbol).Prepend(symbol).Select(called => Dependents(solution, called))];

        return Array.Exists(calling, static projects => projects is []) ? [.. solution.Projects] : [.. calling.SelectMany(static projects => projects).Distinct()];
    }

    public static Project[] Dependents(Solution solution, ISymbol symbol)
    {
        if (solution.GetProject(symbol.ContainingAssembly) is not { } declaring)
            return [];

        var graph = solution.GetProjectDependencyGraph();

        return
        [
            .. Projects(solution, declaring, symbol)
                .SelectMany(project => graph.GetProjectsThatTransitivelyDependOnThisProject(project.Id).Prepend(project.Id))
                .Distinct()
                .Select(solution.GetProject)
                .OfType<Project>(),
        ];
    }

    private static bool SameProjectFile(Project project, Project declaring) =>
        project.Id == declaring.Id || (project.FilePath is { Length: > 0 } path && PathBoundary.SameFile(path, declaring.FilePath));

    internal static async Task<ISymbol?> DeclaredAsync(Project project, string id, CancellationToken cancellationToken)
    {
        if (await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
            return null;

        return DocumentationCommentId.GetFirstSymbolForDeclarationId(id, compilation) is { } twin
            && SymbolEqualityComparer.Default.Equals(twin.ContainingAssembly, compilation.Assembly)
                ? twin
                : null;
    }
}
