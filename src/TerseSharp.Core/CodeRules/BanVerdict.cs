using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class BanVerdict
{
    private const string CultureTraps = "bans.presets.cultureTraps";

    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, ISymbol symbol, RuleContext context)
    {
        if (symbol is INamespaceSymbol)
            return [];

        var index = BanIndex.For(context);
        var type = TypeNamedBy(node, symbol);

        if (index.Find(symbol) is { } direct)
            return Listed(node, symbol, direct, context);

        return (index.Find(type ?? symbol) ?? Around(index, type ?? symbol, node)) is { } found
            ? Listed(node, type ?? symbol, found, context)
            : ObsoleteMark.Judge(node, symbol, type, context);
    }

    public static PolicyAction Capped(PolicyAction asked, RuleContext context)
    {
        var limit = context.Options.Limit(PolicyRule.BannedApis).Action;

        return asked < limit ? asked : limit;
    }

    public static string Shown(ISymbol symbol) => symbol switch
    {
        IMethodSymbol { MethodKind: MethodKind.Constructor } made => "new " + made.ContainingType.Name,
        { ContainingType: { } owner } and not ITypeSymbol => owner.Name + "." + symbol.Name,
        _ => symbol.Name,
    };

    private static ImmutableArray<RuleHit> Listed(SyntaxNode node, ISymbol symbol, BannedApi banned, RuleContext context)
    {
        if (IsOwn(node, symbol, context) || (banned.Origin is CultureTraps && RuleGuards.IsInQuery(node, context)))
            return [];

        var shown = Shown(symbol);

        return [new("uses " + shown + ", which " + banned.Origin + " forbids", banned.Message ?? "write it without " + shown) { Action = Capped(banned.Action, context), Shape = banned.Id + " " + shown }];
    }

    private static INamedTypeSymbol? TypeNamedBy(SyntaxNode node, ISymbol symbol) => (node, symbol) switch
    {
        (ObjectCreationExpressionSyntax, _) => null,
        (ImplicitObjectCreationExpressionSyntax { Parent: EqualsValueClauseSyntax or ArrowExpressionClauseSyntax }, _) => null,
        (_, IMethodSymbol { MethodKind: MethodKind.Constructor } made) => made.ContainingType,
        _ => null,
    };

    private static BannedApi? Around(BanIndex index, ISymbol symbol, SyntaxNode node)
    {
        if (!index.HasNamespaces || symbol is not (INamedTypeSymbol or IMethodSymbol { ReducedFrom: not null }))
            return null;

        for (var space = symbol.ContainingNamespace; space is { IsGlobalNamespace: false }; space = space.ContainingNamespace)
        {
            var name = space.ToDisplayString();

            if (index.Find("N:" + name) is { } found)
                return IsInside(node, name) ? null : found;
        }

        return null;
    }

    private static bool IsInside(SyntaxNode node, string space) => node.Ancestors()
        .OfType<BaseNamespaceDeclarationSyntax>()
        .Any(declared => (declared.Name + ".").StartsWith(space + ".", StringComparison.Ordinal));

    private static bool IsOwn(SyntaxNode node, ISymbol symbol, RuleContext context)
    {
        var owner = (symbol as INamedTypeSymbol ?? symbol.ContainingType)?.OriginalDefinition;

        return owner is { DeclaringSyntaxReferences.IsEmpty: false }
            && node.Ancestors().OfType<BaseTypeDeclarationSyntax>().Any(type => SymbolEqualityComparer.Default.Equals(context.DeclaredBy(type), owner));
    }
}
