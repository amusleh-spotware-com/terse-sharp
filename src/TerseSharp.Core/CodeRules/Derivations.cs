using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class Derivations
{
    public static IEnumerable<INamedTypeSymbol> ChildrenOf(INamedTypeSymbol type, RuleContext context)
    {
        var name = RuleGuards.FullName(type.OriginalDefinition);

        return context.Compilations.SelectMany(compilation => DerivationMap.For(compilation).Children[name]).DistinctBy(RuleGuards.FullName);
    }

    public static bool IsExtended(INamedTypeSymbol type, RuleContext context)
    {
        var name = RuleGuards.FullName(type.OriginalDefinition);

        return context.Compilations.Any(compilation => ExtendedNames.For(compilation).Holds(name)) || IsExtendedElsewhere(type, context);
    }

    public static bool IsExtendedElsewhere(INamedTypeSymbol type, RuleContext context) =>
        context.Project is { } owner && Dependents(owner).Any(project => Extends(project, type));

    public static IEnumerable<Project> Dependents(Project owner)
    {
        var graph = owner.Solution.GetProjectDependencyGraph();

        return owner.Solution.Projects
            .Where(project => project.Id == owner.Id || (owner.FilePath is not null && project.FilePath == owner.FilePath))
            .SelectMany(project => graph.GetProjectsThatTransitivelyDependOnThisProject(project.Id))
            .Distinct()
            .Select(id => owner.Solution.GetProject(id))
            .OfType<Project>();
    }

    private static bool Extends(Project project, INamedTypeSymbol type) =>
        NamingProjects.CanName(project, type.Name) && IsWrittenBase(project, type);

    private static bool IsWrittenBase(Project project, INamedTypeSymbol type) => project.TryGetCompilation(out var compilation)
        ? ExtendedNames.For(compilation).Holds(RuleGuards.FullName(type.OriginalDefinition))
        : WrittenBases.Hold(project, type.Name);
}
