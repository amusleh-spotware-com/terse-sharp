using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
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

        if (Written(node, symbol, index, context) is { } written)
            return [Hit("sets ", Shown(symbol), written, context)];

        if (index.Find(symbol, context.Path) is { } direct)
            return Listed(node, symbol, direct, context);

        return (index.Find(type ?? symbol, context.Path) ?? Around(index, type ?? symbol, node, context.Path)) is { } found
            ? Listed(node, type ?? symbol, found, context)
            : ObsoleteMark.Judge(node, symbol, type, context);
    }

    private static BannedApi? Written(SyntaxNode node, ISymbol symbol, BanIndex index, RuleContext context) =>
        index.HasSetters && symbol is IPropertySymbol { SetMethod: { } setter } && IsWritten(node) && !IsOwn(node, symbol, context) ? index.Find(setter, context.Path) : null;

    private static bool IsWritten(SyntaxNode target) => target.Parent switch
    {
        MemberAccessExpressionSyntax access when access.Name == target => IsWritten(access),
        MemberBindingExpressionSyntax binding => IsWritten(binding),
        ParenthesizedExpressionSyntax inner => IsWritten(inner),
        AssignmentExpressionSyntax assignment => assignment.Left == target,
        PostfixUnaryExpressionSyntax step => step.Kind() is SyntaxKind.PostIncrementExpression or SyntaxKind.PostDecrementExpression,
        PrefixUnaryExpressionSyntax step => step.Kind() is SyntaxKind.PreIncrementExpression or SyntaxKind.PreDecrementExpression,
        ArgumentSyntax { Parent: TupleExpressionSyntax tuple } => IsWritten(tuple),
        _ => false,
    };

    public static PolicyAction Capped(PolicyAction asked, RuleContext context) => Capped(asked, PolicyRule.BannedApis, context.Options);

    public static PolicyAction Capped(PolicyAction asked, PolicyRule rule, PolicyOptions options)
    {
        var limit = options.Limit(rule).Action;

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

        return [Hit("uses ", Shown(symbol), banned, context)];
    }

    private static RuleHit Hit(string verb, string shown, BannedApi banned, RuleContext context) =>
        new(verb + shown + ", which " + banned.Origin + " forbids", banned.Message ?? "write it without " + shown) { Action = Capped(banned.Action, context), Shape = banned.Id + " " + shown };

    private static INamedTypeSymbol? TypeNamedBy(SyntaxNode node, ISymbol symbol) => (node, symbol) switch
    {
        (ObjectCreationExpressionSyntax, _) => null,
        (ImplicitObjectCreationExpressionSyntax { Parent: EqualsValueClauseSyntax or ArrowExpressionClauseSyntax }, _) => null,
        (_, IMethodSymbol { MethodKind: MethodKind.Constructor } made) => made.ContainingType,
        _ => null,
    };

    private static BannedApi? Around(BanIndex index, ISymbol symbol, SyntaxNode node, string path)
    {
        if (!index.HasNamespaces || symbol is not (INamedTypeSymbol or IMethodSymbol { ReducedFrom: not null }))
            return null;

        for (var space = symbol.ContainingNamespace; space is { IsGlobalNamespace: false }; space = space.ContainingNamespace)
        {
            var name = space.ToDisplayString();

            if (index.Find("N:" + name, path) is { } found)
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
