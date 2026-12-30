using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class InheritanceNames
{
    public static Task ForUsesAsync(Solution solution, ISymbol symbol, IEnumerable<Document> naming, CancellationToken cancellationToken) => symbol switch
    {
        INamedTypeSymbol => RoslynIndex.Aliases.FillAsync(Holding(naming), cancellationToken),
        not (IMethodSymbol or IPropertySymbol or IEventSymbol) => Task.CompletedTask,
        _ when IsSearchedEverywhere(symbol) => ReadAsync(solution, symbol, null, cancellationToken),
        _ when IsImplementable(symbol) => ReadAsync(solution, symbol, Holding(naming), cancellationToken),
        _ => Task.CompletedTask,
    };

    public static Task ForDerivedAsync(Solution solution, ISymbol symbol, IReadOnlyCollection<Project>? searched, CancellationToken cancellationToken) =>
        symbol is INamedTypeSymbol { IsSealed: false, TypeKind: TypeKind.Interface or TypeKind.Class } || IsImplementable(symbol)
            ? ReadAsync(solution, symbol, searched, cancellationToken)
            : Task.CompletedTask;

    private static Project[] Holding(IEnumerable<Document> naming) => [.. naming.Select(static document => document.Project).Distinct()];

    private static Task ReadAsync(Solution solution, ISymbol symbol, IReadOnlyCollection<Project>? searched, CancellationToken cancellationToken) =>
        solution.GetProject(symbol.ContainingAssembly, cancellationToken) is { } declaring
            ? RoslynIndex.Bases.FillAsync(Reached(solution, declaring, searched), cancellationToken)
            : Task.CompletedTask;

    private static IEnumerable<Project> Reached(Solution solution, Project declaring, IReadOnlyCollection<Project>? searched)
    {
        var graph = solution.GetProjectDependencyGraph();
        HashSet<ProjectId> reached = [declaring.Id, .. graph.GetProjectsThatTransitivelyDependOnThisProject(declaring.Id)];

        if (searched is not null)
            reached.IntersectWith(searched.Select(static project => project.Id).SelectMany(id => graph.GetProjectsThatThisProjectTransitivelyDependsOn(id).Prepend(id)));

        return reached.Select(solution.GetProject).OfType<Project>();
    }

    private static bool IsImplementable(ISymbol symbol) =>
        symbol.ContainingType is { TypeKind: TypeKind.Interface } || SymbolDerivation.CanBeOverridden(symbol);

    private static bool IsSearchedEverywhere(ISymbol symbol) =>
        symbol is { DeclaredAccessibility: Accessibility.Public, ContainingType: { TypeKind: TypeKind.Class, IsSealed: false } };
}
