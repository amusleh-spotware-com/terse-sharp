using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FindSymbols;

namespace TerseSharp.Core;

internal static class UnwrittenSymbols
{
    public static string[] Declared(ISymbol symbol) =>
        [.. symbol.DeclaringSyntaxReferences.Select(static reference => UnwrittenUses.Read(reference.GetSyntax())).OfType<string>().Distinct(StringComparer.Ordinal)];

    public static async Task<InactiveReach> ConfirmedAsync(InactiveReach reach, ISymbol symbol, Solution solution, CancellationToken cancellationToken) =>
        reach.Unwritten is [] || await IsReachableAsync(symbol, solution, cancellationToken).ConfigureAwait(false)
            ? reach
            : reach with { Unwritten = [] };

    public static async Task<InactiveReach> ConfirmedAsync(InactiveReach reach, SolutionChange change, DeclaredShape[] altered, CancellationToken cancellationToken)
    {
        if (reach.Unwritten is [])
            return reach;

        HashSet<string> confirmed = [with(StringComparer.Ordinal)];

        foreach (var document in change.Changed.Select(change.Before.GetDocument).OfType<Document>())
            confirmed.UnionWith(await ReachableAsync(document, altered, cancellationToken).ConfigureAwait(false));

        return reach with { Unwritten = Array.FindAll(reach.Unwritten, confirmed.Contains) };
    }

    private static async Task<List<string>> ReachableAsync(Document document, DeclaredShape[] altered, CancellationToken cancellationToken)
    {
        List<string> reachable = [];

        if (await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model)
            return reachable;

        var root = await model.SyntaxTree.GetRootAsync(cancellationToken).ConfigureAwait(false);

        foreach (var member in root.DescendantNodes().OfType<MemberDeclarationSyntax>())
        {
            if (AlteredUse(member, altered) is { } use && model.GetDeclaredSymbol(member, cancellationToken) is { } symbol && await IsReachableAsync(symbol, document.Project.Solution, cancellationToken).ConfigureAwait(false))
                reachable.Add(use);
        }

        return reachable;
    }

    private static string? AlteredUse(MemberDeclarationSyntax member, DeclaredShape[] altered) =>
        UnwrittenUses.Read(member) is { } use && Array.Exists(altered, shape => string.Equals(shape.Unwritten, use, StringComparison.Ordinal) && string.Equals(shape.Container, AlteredNames.Path(member.Parent), StringComparison.Ordinal))
            ? use
            : null;

    private static async Task<bool> IsReachableAsync(ISymbol symbol, Solution solution, CancellationToken cancellationToken)
    {
        if (symbol is not IMethodSymbol { IsStatic: false } method)
            return true;

        var implemented = method.ExplicitInterfaceImplementations.FirstOrDefault();

        return ((implemented ?? method).Name, implemented) switch
        {
            ("Add", not null) => false,
            ("Add", _) => await OffersAsync(method.ContainingType, SpecialType.System_Collections_IEnumerable, solution, cancellationToken).ConfigureAwait(false),
            ("Dispose", not null) => Offers(implemented.ContainingType, SpecialType.System_IDisposable),
            ("Dispose", _) => method.ContainingType.IsRefLikeType || await OffersAsync(method.ContainingType, SpecialType.System_IDisposable, solution, cancellationToken).ConfigureAwait(false),
            _ => true,
        };
    }

    private static async Task<bool> OffersAsync(INamedTypeSymbol type, SpecialType wanted, Solution solution, CancellationToken cancellationToken) =>
        Offers(type, wanted)
        || (type is { TypeKind: TypeKind.Class, IsSealed: false }
            && (await SymbolFinder.FindDerivedClassesAsync(type, solution, transitive: true, cancellationToken: cancellationToken).ConfigureAwait(false)).Any(derived => Offers(derived, wanted)));

    private static bool Offers(INamedTypeSymbol type, SpecialType wanted) =>
        type.SpecialType == wanted || type.AllInterfaces.Any(implemented => implemented.SpecialType == wanted);
}
