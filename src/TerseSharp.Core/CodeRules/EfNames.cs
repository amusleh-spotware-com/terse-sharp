using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class EfNames
{
    public const string DbSet = Space + ".DbSet`1";

    public const string Queryable = "System.Linq.IQueryable";

    private const string Space = "Microsoft.EntityFrameworkCore";

    public static bool IsEf(ISymbol? symbol) =>
        symbol?.ContainingNamespace?.ToDisplayString().StartsWith(Space, StringComparison.Ordinal) is true;

    public static bool IsContext(ITypeSymbol? type) => RuleGuards.IsOrDerivesFrom(type, SharedContexts.DbContext);

    public static bool IsGenerated(SyntaxNode node) => FileOrigin.IsGenerated(node.AncestorsAndSelf().Last());

    public static bool HasSetOf(INamedTypeSymbol context, ITypeSymbol entity) =>
        context.GetMembers().OfType<IPropertySymbol>().Any(set => ExceptionSyntax.IsKindOf(StoredIn(set.Type), entity));

    private static ITypeSymbol? StoredIn(ITypeSymbol set) =>
        set is INamedTypeSymbol { TypeArguments: [var stored] } && RuleGuards.IsOrDerivesFrom(set, DbSet) ? stored : null;
}
