using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class DerivationScope
{
    public static async Task<ImmutableHashSet<Project>?> ProjectsAsync(DocumentIndex index, Solution solution, ISymbol symbol, CancellationToken cancellationToken)
    {
        if (Root(symbol) is not { } root || Uncompiled(solution, root, cancellationToken) is not { } reachable)
            return null;

        var facts = await index.FactsAsync(reachable, cancellationToken).ConfigureAwait(false);
        var generating = Array.FindAll(reachable, project => index.Generates(project, facts[project.Id]));
        var generated = await GeneratedAsync(generating, cancellationToken).ConfigureAwait(false);
        var written = reachable.SelectMany(project => facts[project.Id].SelectMany(static document => document.Links).Select(link => new ProjectLink(project, link)));

        return [.. Deriving(root.Name, written.Concat(generated))];
    }

    private static INamedTypeSymbol? Root(ISymbol symbol) =>
        (symbol as INamedTypeSymbol ?? Owner(symbol))?.OriginalDefinition is { TypeKind: TypeKind.Interface or TypeKind.Class, SpecialType: SpecialType.None } type
        && type.Locations.All(static location => location.IsInSource)
            ? type
            : null;

    private static INamedTypeSymbol? Owner(ISymbol member) =>
        member.ContainingType is { TypeKind: TypeKind.Interface } || SymbolDerivation.CanBeOverridden(member) ? member.ContainingType : null;

    private static Project[]? Uncompiled(Solution solution, INamedTypeSymbol root, CancellationToken cancellationToken)
    {
        if (solution.GetProject(root.ContainingAssembly, cancellationToken) is not { } declaring)
            return null;

        Project[] reachable =
        [
            declaring,
            .. solution.GetProjectDependencyGraph()
                .GetProjectsThatTransitivelyDependOnThisProject(declaring.Id)
                .Select(id => solution.GetProject(id))
                .OfType<Project>()
                .Where(static project => project.SupportsCompilation),
        ];

        return Array.TrueForAll(reachable, static project => project.Language is LanguageNames.CSharp)
            && Array.Exists(reachable, static project => !project.TryGetCompilation(out _))
                ? reachable
                : null;
    }

    private static async Task<ProjectLink[]> GeneratedAsync(Project[] projects, CancellationToken cancellationToken)
    {
        var links = new ProjectLink[projects.Length][];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, projects.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) => links[index] = await GeneratedAsync(projects[index], token).ConfigureAwait(false)).ConfigureAwait(false);

        return [.. links.SelectMany(static found => found)];
    }

    private static async Task<ProjectLink[]> GeneratedAsync(Project project, CancellationToken cancellationToken)
    {
        List<ProjectLink> links = [];

        foreach (var document in await project.GetSourceGeneratedDocumentsAsync(cancellationToken).ConfigureAwait(false))
        {
            if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } root)
                links.AddRange(DocumentFacts.From(root).Links.Select(link => new ProjectLink(project, link)));
        }

        return [.. links];
    }

    private static HashSet<Project> Deriving(string root, IEnumerable<ProjectLink> links)
    {
        var byBase = links
            .SelectMany(static entry => entry.Link.Bases, static (entry, name) => (Base: name, entry.Project, Derived: entry.Link.Name))
            .ToLookup(static entry => entry.Base, StringComparer.Ordinal);
        HashSet<string> names = [with(StringComparer.Ordinal), root];
        var pending = new Queue<string>([root]);
        HashSet<Project> projects = [];

        while (pending.TryDequeue(out var name))
        {
            foreach (var entry in byBase[name])
            {
                projects.Add(entry.Project);

                if (names.Add(entry.Derived))
                    pending.Enqueue(entry.Derived);
            }
        }

        return projects;
    }

    private readonly record struct ProjectLink(Project Project, BaseLink Link);
}
