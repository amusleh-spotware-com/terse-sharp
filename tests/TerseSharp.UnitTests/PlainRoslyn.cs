using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

internal static class PlainRoslyn
{
    public static async Task<ISymbol[]> SearchedAsync(Project project, string query, CancellationToken cancellationToken)
    {
        var listed = await SymbolFinder.FindSourceDeclarationsWithPatternAsync(project, query, cancellationToken);
        var name = new NamePattern(query);
        ISymbol[] declared = await project.GetCompilationAsync(cancellationToken) is { } compilation ? [.. compilation.GetSymbolsWithName(name.Matches, SymbolFilter.All, cancellationToken).Where(name.Within)] : [];

        return listed.Any() ? [.. listed] : Array.FindAll(declared, static symbol => !symbol.IsImplicitlyDeclared && IsUnlisted(symbol));
    }

    public static async Task<string> UsedAsync(Solution solution, ISymbol symbol, CancellationToken cancellationToken) =>
        Used(symbol, await SymbolFinder.FindReferencesAsync(symbol, solution, cancellationToken));

    public static string Used(ISymbol symbol, IEnumerable<ReferencedSymbol> found) => Joined(
        SourcePosition.Distinct(WrittenReferences.Of(symbol, found)).Select(static location => location.Location.GetLineSpan() + " " + location.CandidateReason + " " + location.IsImplicit));

    public static string Listed(IEnumerable<ISymbol> symbols) => Joined(symbols.Select(static symbol => SymbolId.From(symbol).Value + " " + SymbolFormat.Location(symbol)));

    public static IEnumerable<ISymbol> Declared(Compilation compilation) => Types(compilation.Assembly.GlobalNamespace)
        .SelectMany(static type => type.GetMembers().Where(static member => member is not INamedTypeSymbol).Prepend(type))
        .Where(static symbol => symbol is { IsImplicitlyDeclared: false, Name.Length: > 0 } and not IMethodSymbol { AssociatedSymbol: not null });

    private static bool IsUnlisted(ISymbol symbol) => symbol is IMethodSymbol { MethodKind: MethodKind.Destructor }
        || symbol.DeclaringSyntaxReferences.Any(static reference => reference.SyntaxTree.FilePath.EndsWith(".g.cs", StringComparison.Ordinal));

    private static IEnumerable<INamedTypeSymbol> Types(INamespaceOrTypeSymbol owner) => owner.GetMembers()
        .OfType<INamespaceOrTypeSymbol>()
        .SelectMany(static member => member is INamedTypeSymbol type ? Types(type).Prepend(type) : Types(member));

    private static string Joined(IEnumerable<string> lines) => string.Join('\n', lines.Order(StringComparer.Ordinal));
}
