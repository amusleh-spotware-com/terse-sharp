using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed record EfRegion(SyntaxNode Code, ExpressionSyntax Root);

internal static class EfRegions
{
    public static bool MayHold(SyntaxNode node) =>
        node.Ancestors().Any(static ancestor => ancestor is LambdaExpressionSyntax or QueryClauseSyntax);

    public static EfRegion? Around(SyntaxNode node, RuleContext context) =>
        node.Ancestors().Select(ancestor => RegionOf(ancestor, context)).OfType<EfRegion>().FirstOrDefault();

    public static bool ReadsRow(SyntaxNode part, EfRegion region, RuleContext context) => part
        .DescendantNodesAndSelf()
        .OfType<IdentifierNameSyntax>()
        .Any(name => IsRow(name, region, context));

    private static EfRegion? RegionOf(SyntaxNode ancestor, RuleContext context) => ancestor switch
    {
        LambdaExpressionSyntax { Parent: ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } call } } when IsDecided(call, access, context) => Rooted(ancestor, access.Expression, context),
        WhereClauseSyntax or OrderByClauseSyntax => Queried(ancestor.FirstAncestorOrSelf<QueryExpressionSyntax>(), context),
        _ => null,
    };

    private static bool IsDecided(InvocationExpressionSyntax call, MemberAccessExpressionSyntax access, RuleContext context) =>
        EfOperators.Decides(access.Name.Identifier.ValueText) && EfOperators.RunsInDatabase(call, context);

    private static EfRegion? Queried(QueryExpressionSyntax? query, RuleContext context) =>
        query is null ? null : Rooted(query, query.FromClause.Expression, context);

    private static EfRegion? Rooted(SyntaxNode code, ExpressionSyntax source, RuleContext context) =>
        EfChains.RootOf(source, context) is { } root ? new(code, root) : null;

    private static bool IsRow(IdentifierNameSyntax name, EfRegion region, RuleContext context) => context.SymbolOf(name) switch
    {
        IRangeVariableSymbol range => range.DeclaringSyntaxReferences.Any(declared => region.Code.Span.Contains(declared.Span)),
        IParameterSymbol { DeclaringSyntaxReferences: [var declared] } => IsRowOf(declared.GetSyntax(context.Token).FirstAncestorOrSelf<LambdaExpressionSyntax>(), region, context),
        _ => false,
    };

    private static bool IsRowOf(LambdaExpressionSyntax? owner, EfRegion region, RuleContext context)
    {
        if (owner is null || !region.Code.Span.Contains(owner.Span))
            return false;

        return owner == region.Code || (SourceOf(owner) is { } source && ReadsRow(source, region, context));
    }

    private static ExpressionSyntax? SourceOf(LambdaExpressionSyntax owner) =>
        owner.Parent?.Parent?.Parent is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } ? access.Expression : null;
}
