using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SpanMembers
{
    public const string Owner = "System.MemoryExtensions";

    public static bool TakesText(RuleContext context, string member) =>
        Has(context, member, static method => method.Parameters is [_, { Type.Name: "ReadOnlySpan" }]);

    public static bool TakesElement(RuleContext context, string member) =>
        Has(context, member, static method => method.Parameters is [_, { Type.TypeKind: TypeKind.TypeParameter }]);

    public static bool TakesComparison(RuleContext context, string member) =>
        Has(context, member, static method => method.Parameters is [_, { Type.Name: "ReadOnlySpan" }, { Type.Name: nameof(StringComparison) }]);

    public static bool TakesRanges(RuleContext context) =>
        Has(context, nameof(string.Split), static method => method.Parameters is [_, { Type.Name: "Span" }, ..]);

    public static bool AllowsLocal(SyntaxNode node, RuleContext context) =>
        !IsSuspended(node.Ancestors().FirstOrDefault(IsFunction)) || context.Compiles(LanguageFeature.ParamsSpan);

    public static bool Waits(SyntaxNode node) => node.DescendantNodesAndSelf().Any(static inner => inner is AwaitExpressionSyntax or YieldStatementSyntax);

    private static bool Has(RuleContext context, string member, Func<IMethodSymbol, bool> fits) =>
        !context.Compilations.IsDefaultOrEmpty
        && context.Compilations.All(compilation => compilation.GetTypesByMetadataName(Owner).Any(type => type.GetMembers(member).OfType<IMethodSymbol>().Any(fits)));

    private static bool IsFunction(SyntaxNode node) =>
        node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or BaseMethodDeclarationSyntax or AccessorDeclarationSyntax;

    private static bool IsSuspended(SyntaxNode? function) => function is not null
        && (function.ChildTokens().Any(static token => token.IsKind(SyntaxKind.AsyncKeyword)) || function.DescendantNodes().Any(static node => node is YieldStatementSyntax));
}
