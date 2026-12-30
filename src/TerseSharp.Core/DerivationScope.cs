using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class DerivationScope
{
    public static async Task<ImmutableHashSet<Project>?> ProjectsAsync(GeneratedIndex index, Solution solution, ISymbol symbol, CancellationToken cancellationToken)
    {
        if (Root(symbol) is not { } root || Uncompiled(solution, root, cancellationToken) is not { } reachable)
            return null;

        var documents = await index.ReadAsync(solution, reachable, cancellationToken).ConfigureAwait(false);

        return [.. await DerivingAsync(root.Name, name => BasedOnAsync(index.Facts, documents, reachable, name, cancellationToken)).ConfigureAwait(false)];
    }

    private static async Task<Derived[]> BasedOnAsync(DocumentIndex facts, NamedDocuments documents, Project[] reachable, string name, CancellationToken cancellationToken)
    {
        var wanted = documents.Table.Named(name);
        var found = new Derived[reachable.Length][];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, reachable.Length),
            ParallelWork.Options(cancellationToken),
            async (at, token) => found[at] =
            [
                .. (await facts.LinksAsync(documents.Holding(reachable[at], wanted), token).ConfigureAwait(false))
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
}
