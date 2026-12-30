using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class UnwrittenSymbols
{
    public static string[] Declared(ISymbol symbol) => IsReachable(symbol)
        ? [.. symbol.DeclaringSyntaxReferences.Select(static reference => UnwrittenUses.Read(reference.GetSyntax())).OfType<string>().Distinct(StringComparer.Ordinal)]
        : [];

    public static async Task<InactiveReach> ConfirmedAsync(InactiveReach reach, SolutionChange change, CancellationToken cancellationToken)
    {
        if (reach.Unwritten is [])
            return reach;

        HashSet<string> confirmed = [with(StringComparer.Ordinal)];

        foreach (var id in change.Changed)
        {
            if (change.Before.GetDocument(id) is { } document && await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is { } model)
                confirmed.UnionWith(await ReachableAsync(model, cancellationToken).ConfigureAwait(false));
        }

        return reach with { Unwritten = Array.FindAll(reach.Unwritten, confirmed.Contains) };
    }

    private static async Task<IEnumerable<string>> ReachableAsync(SemanticModel model, CancellationToken cancellationToken) =>
        (await model.SyntaxTree.GetRootAsync(cancellationToken).ConfigureAwait(false))
            .DescendantNodes()
            .OfType<MemberDeclarationSyntax>()
            .Where(member => UnwrittenUses.Read(member) is not null && model.GetDeclaredSymbol(member, cancellationToken) is { } symbol && IsReachable(symbol))
            .Select(UnwrittenUses.Read)
            .OfType<string>();

    private static bool IsReachable(ISymbol symbol) => symbol switch
    {
        IMethodSymbol { IsStatic: false, Name: "Add", ContainingType: { } type } => Offers(type, SpecialType.System_Collections_IEnumerable),
        IMethodSymbol { IsStatic: false, Name: "Dispose", ContainingType: { } type } => type.IsRefLikeType || Offers(type, SpecialType.System_IDisposable),
        _ => true,
    };

    private static bool Offers(INamedTypeSymbol type, SpecialType wanted) =>
        type.SpecialType == wanted || type.AllInterfaces.Any(implemented => implemented.SpecialType == wanted);
}
