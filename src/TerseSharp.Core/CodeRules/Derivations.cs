using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class Derivations
{
    private static readonly ConditionalWeakTable<SyntaxNode, FrozenSet<string>> Written = [];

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
        : project.Documents.Any(document => document.TryGetSyntaxRoot(out var root) && Written.GetValue(root, Named).Contains(type.Name));

    private static FrozenSet<string> Named(SyntaxNode root) => root
        .DescendantNodes(static node => node is not (BlockSyntax or ArrowExpressionClauseSyntax or EqualsValueClauseSyntax))
        .Where(static node => node is BaseListSyntax or TypeConstraintSyntax)
        .SelectMany(static node => node.DescendantTokens())
        .Where(static token => token.IsKind(SyntaxKind.IdentifierToken))
        .Select(static token => token.ValueText)
        .ToFrozenSet(StringComparer.Ordinal);
}
