using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class DerivationScope
{
    public static async Task<ImmutableHashSet<Project>?> ProjectsAsync(DocumentIndex index, SolutionWords words, Solution solution, ISymbol symbol, CancellationToken cancellationToken)
    {
        if (Root(symbol) is not { } root || Uncompiled(solution, root, cancellationToken) is not { } reachable)
            return null;

        var prompts = words.Table.Named(GeneratorPrompt.Words);
        var generated = await GeneratedAsync(project => index.GeneratesAsync(project, words.Holding(project.Id, prompts), cancellationToken), reachable, cancellationToken).ConfigureAwait(false);
        var byBase = generated
            .SelectMany(static entry => entry.Link.Bases, static (entry, name) => (Base: name, entry.Project, Derived: entry.Link.Name))
            .ToLookup(static entry => entry.Base, static entry => new Derived(entry.Project, entry.Derived), StringComparer.Ordinal);

        return [.. await DerivingAsync(root.Name, async name => [.. byBase[name], .. await WrittenAsync(index, words, reachable, name, cancellationToken).ConfigureAwait(false)]).ConfigureAwait(false)];
    }

    private static async Task<Derived[]> WrittenAsync(DocumentIndex index, SolutionWords words, Project[] reachable, string name, CancellationToken cancellationToken)
    {
        var wanted = words.Table.Named(name);
        var found = new Derived[reachable.Length][];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, reachable.Length),
            ParallelWork.Options(cancellationToken),
            async (at, token) => found[at] =
            [
                .. (await index.LinksAsync(reachable[at], words.Holding(reachable[at].Id, wanted), token).ConfigureAwait(false))
                    .Where(link => link.Bases.Contains(name, StringComparer.Ordinal))
                    .Select(link => new Derived(reachable[at], link.Name)),
            ]).ConfigureAwait(false);

        return [.. found.SelectMany(static links => links)];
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

    private static async Task<ProjectLink[]> GeneratedAsync(Func<Project, ValueTask<bool>> isGenerating, Project[] projects, CancellationToken cancellationToken)
    {
        var links = new ProjectLink[projects.Length][];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, projects.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) => links[index] = await isGenerating(projects[index]).ConfigureAwait(false) ? await GeneratedAsync(projects[index], token).ConfigureAwait(false) : []).ConfigureAwait(false);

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

    private static async Task<HashSet<Project>> DerivingAsync(string root, Func<string, Task<Derived[]>> basedOn)
    {
        HashSet<string> names = [with(StringComparer.Ordinal), root];
        var pending = new Queue<string>([root]);
        HashSet<Project> projects = [];

        while (pending.TryDequeue(out var name))
        {
            foreach (var entry in await basedOn(name).ConfigureAwait(false))
            {
                projects.Add(entry.Project);

                if (names.Add(entry.Name))
                    pending.Enqueue(entry.Name);
            }
        }

        return projects;
    }

    private readonly record struct Derived(Project Project, string Name);

    private readonly record struct ProjectLink(Project Project, BaseLink Link);
}
