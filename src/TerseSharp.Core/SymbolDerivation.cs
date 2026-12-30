using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;

namespace TerseSharp.Core;

public static class SymbolDerivation
{
    public static async Task<ISymbol[]> FindAsync(LoadedWorkspace workspace, ISymbol symbol, CancellationToken cancellationToken)
    {
        var solution = workspace.Solution;
        List<ISymbol> found = [];

        foreach (var linked in await LinkedSymbols.FindAsync(solution, symbol, cancellationToken).ConfigureAwait(false))
        {
            var projects = await DerivationScope.ProjectsAsync(workspace.Indexes.Generated, solution, linked, cancellationToken).ConfigureAwait(false);

            await InheritanceNames.ForDerivedAsync(solution, linked, projects, cancellationToken).ConfigureAwait(false);

            found.AddRange(await FindAsync(solution, linked, cancellationToken, projects).ConfigureAwait(false));
        }

        return [.. found.DistinctBy(Declared)];
    }

    private static (string Id, string? Path, int Start) Declared(ISymbol symbol)
    {
        var location = symbol.Locations.FirstOrDefault(static candidate => candidate.IsInSource);

        return (SymbolId.From(symbol).Value, location?.SourceTree?.FilePath, location?.SourceSpan.Start ?? -1);
    }

    public static async Task<ISymbol[]> FindAsync(Solution solution, ISymbol symbol, CancellationToken cancellationToken, IImmutableSet<Project>? projects = null)
    {
        var found = new List<ISymbol>();

        found.AddRange(await SymbolFinder
            .FindImplementationsAsync(symbol, solution, projects, cancellationToken)
            .ConfigureAwait(false));

        if (symbol is INamedTypeSymbol { TypeKind: TypeKind.Class } named)
        {
            found.AddRange(await SymbolFinder
                .FindDerivedClassesAsync(named, solution, transitive: true, projects, cancellationToken)
                .ConfigureAwait(false));
        }

        if (symbol is IMethodSymbol or IPropertySymbol or IEventSymbol && CanBeOverridden(symbol))
        {
            found.AddRange(await SymbolFinder
                .FindOverridesAsync(symbol, solution, projects, cancellationToken)
                .ConfigureAwait(false));
        }

        return [.. found.Distinct<ISymbol>(SymbolEqualityComparer.Default)];
    }

    public static bool CanBeOverridden(ISymbol member) =>
        member is { IsSealed: false, ContainingType: { IsSealed: false, IsValueType: false } }
            and ({ IsVirtual: true } or { IsAbstract: true } or { IsOverride: true });

    public static bool IsJoined(ISymbol member) =>
        member is IMethodSymbol or IPropertySymbol or IEventSymbol
        && member.ContainingType is { IsStatic: false } type
        && (type.TypeKind is TypeKind.Interface || CanBeOverridden(member) || member.IsOverride || Implements(member, type));

    private static bool Implements(ISymbol member, INamedTypeSymbol type) =>
        type.AllInterfaces.Any(contract => contract.MemberNames.Contains(member.Name[(member.Name.LastIndexOf('.') + 1)..], StringComparer.Ordinal))
        || (member.DeclaredAccessibility is Accessibility.Public && type is { TypeKind: TypeKind.Class, IsSealed: false });

    public static string WhyEmpty(ISymbol symbol) => symbol switch
    {
        INamedTypeSymbol { TypeKind: TypeKind.Interface } => "nothing in this solution implements it",
        INamedTypeSymbol { IsSealed: true } closed => closed.Name + " is a sealed " + SymbolFormat.Kind(closed) + ", so nothing can derive from it",
        INamedTypeSymbol => "nothing in this solution derives from it",
        { ContainingType.TypeKind: TypeKind.Interface } => "nothing in this solution implements it",
        { IsAbstract: false, IsVirtual: false, IsOverride: false } member => member.Name + " is not virtual, abstract or an interface member, so nothing can override it",
        _ => "nothing in this solution overrides or implements it",
    };
}
