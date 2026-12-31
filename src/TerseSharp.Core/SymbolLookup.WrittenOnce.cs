using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

public static partial class SymbolLookup
{
    private const int MostSynthesized = 3;

    private static readonly string[] Synthesized = ["Equals", "GetHashCode", "ToString", "PrintMembers", "Deconstruct", "EqualityContract"];

    private readonly record struct DeclaredPlace(string? Assembly, string? File, int Start);

    private static async Task<bool?> IsWrittenOnceAsync(LoadedWorkspace workspace, ISymbol symbol, SymbolQuery query, CancellationToken cancellationToken)
    {
        var name = SymbolReference.Searched(query);

        if (await new ExactDeclarations(workspace, name).FindAsync(NameCap, cancellationToken).ConfigureAwait(false) is not { } named)
            return null;

        if (named.IsSaturated && !IsConstructor(symbol))
            return false;

        var written = named.Exact;

        if (Array.Exists(written, static found => found.Declaration.Node is BaseNamespaceDeclarationSyntax))
            return null;

        return written.Length * (Synthesized.Contains(name, StringComparer.Ordinal) ? MostSynthesized : 1) <= NameCap
            ? IsOnlyMatch(symbol, query, Array.FindAll(written, found => MayMatch(found.Declaration.Node, query)))
            : null;
    }

    internal static async Task<bool?> IsWrittenOnlyInAsync(LoadedWorkspace workspace, SyntaxNode node, SymbolQuery query, CancellationToken cancellationToken)
    {
        var named = await new ExactDeclarations(workspace, SymbolReference.Searched(query)).FindAsync(NameCap, cancellationToken).ConfigureAwait(false);

        if (named is not { IsSaturated: false, Exact: { Length: > 0 and <= NameCap } written })
            return named is { IsSaturated: true } ? false : null;

        DeclaredPlace[] places = [.. written.Where(found => MayMatch(found.Declaration.Node, query)).Select(static found => Placed(found.Document.Project.AssemblyName, found.Declaration.Node)).Distinct()];

        return places is [var only] && only == Placed(only.Assembly, node) && !Array.Exists(written, static found => found.Declaration.Node is BaseNamespaceDeclarationSyntax) ? true : null;
    }

    private static bool? IsOnlyMatch(ISymbol symbol, SymbolQuery query, Located[] matching)
    {
        var type = symbol as INamedTypeSymbol ?? symbol.ContainingType;

        if (type is null || !SymbolReference.Matches(symbol, query) || !AreOfOneProject(matching) || !AreIn(type, matching, isType: symbol is INamedTypeSymbol || IsConstructor(symbol)))
            return null;

        return symbol is INamedTypeSymbol
            || type.GetMembers(query.Member).Where(member => SymbolReference.Matches(member, query)).DistinctBy(Describe, StringComparer.Ordinal).Take(2).Count() is 1;
    }

    private static bool IsConstructor(ISymbol symbol) => symbol is IMethodSymbol { MethodKind: MethodKind.Constructor };

    private static bool AreOfOneProject(Located[] matching) => matching switch
    {
        [] => false,
        [var first, .. var others] => Array.TrueForAll(others, found => found.Document.Project.Id == first.Document.Project.Id) || matching.Select(static found => Placed(found.Document.Project.AssemblyName, found.Declaration.Node)).Distinct().Count() is 1,
    };

    private static bool AreIn(INamedTypeSymbol type, Located[] matching, bool isType)
    {
        HashSet<DeclaredPlace> places = [.. type.DeclaringSyntaxReferences.Select(reference => new DeclaredPlace(type.ContainingAssembly?.Name, reference.SyntaxTree.FilePath, reference.Span.Start))];

        return Array.TrueForAll(matching, found => (isType ? found.Declaration.Node : Owner(found.Declaration.Node)) is { } node && places.Contains(Placed(found.Document.Project.AssemblyName, node)));
    }

    private static BaseTypeDeclarationSyntax? Owner(SyntaxNode node) => node.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault();

    private static DeclaredPlace Placed(string? assembly, SyntaxNode node) => new(assembly, node.SyntaxTree.FilePath, node.SpanStart);

    private static bool MayMatch(SyntaxNode node, SymbolQuery query) => query.Member is WellKnownMemberNames.InstanceConstructorName
        ? WrittenShape.IsNamed(node, query.ContainingType)
        : WrittenShape.MayBeIn(node, query.ContainingType);
}
