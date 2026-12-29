using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LinqCalls
{
    private const string Owner = "System.Linq.Enumerable";

    public static bool IsLinq(SyntaxNode call, RuleContext context) => context.SymbolOf(call) is IMethodSymbol method && IsLinq(method);

    public static bool IsLinq(IMethodSymbol method) => RuleGuards.IsNamed(method.ContainingType, Owner);

    public static ExpressionSyntax? SourceOf(ExpressionSyntax copy) => copy is InvocationExpressionSyntax
    {
        Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(Enumerable.ToList) or nameof(Enumerable.ToArray), Expression: var source },
        ArgumentList.Arguments: [],
    }
        ? source
        : null;

    public static bool IsPlainCopy(ExpressionSyntax copy, ExpressionSyntax source, RuleContext context) =>
        context.SymbolOf(copy) is IMethodSymbol method && CopiesPlainItems(method) && !IsQueried(source, context);

    public static bool Offers(RuleContext context, string member, int parameters) =>
        !context.Compilations.IsDefaultOrEmpty
        && context.Compilations.All(compilation => compilation.GetTypesByMetadataName(Owner).Any(type => Declares(type, member, parameters)));

    private static bool Declares(INamedTypeSymbol type, string member, int parameters) =>
        type.GetMembers(member).OfType<IMethodSymbol>().Any(method => method.Parameters.Length == parameters);

    private static bool CopiesPlainItems(IMethodSymbol method) => ItemOf(method) is { } item && !TaskTypes.IsWork(item);

    private static ITypeSymbol? ItemOf(IMethodSymbol method) => method switch
    {
        { TypeArguments: [var item] } when IsLinq(method) => item,
        { ContainingType: { TypeArguments: [var item] } owner } when RuleGuards.IsNamed(owner, "System.Collections.Generic.List`1") => item,
        _ => null,
    };

    private static bool IsQueried(ExpressionSyntax source, RuleContext context) =>
        RuleGuards.IsInQuery(source, context)
        || source.DescendantNodesAndSelf().OfType<ExpressionSyntax>().Any(step => RuleGuards.IsOrDerivesFrom(context.TypeOf(step), "System.Linq.IQueryable"));
}
