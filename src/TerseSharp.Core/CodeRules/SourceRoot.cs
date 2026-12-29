using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SourceRoot
{
    public static bool IsSettled(ExpressionSyntax source, SyntaxNode code, RuleContext context) =>
        RootOf(source, context) is { } root && !IsMentioned(root, source, code, context) && IsUnwatched(source, code, context);

    private static bool IsUnwatched(ExpressionSyntax source, SyntaxNode code, RuleContext context) =>
        !IsConcurrent(context.TypeOf(source)) && QuietCode.IsQuiet(source, context) && QuietCode.IsQuiet(code, context);

    private static ISymbol? RootOf(ExpressionSyntax source, RuleContext context) => source switch
    {
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } call when LinqCalls.IsLinq(call, context) => RootOf(access.Expression, context),
        MemberAccessExpressionSyntax access when context.SymbolOf(access) is IPropertySymbol { IsStatic: false } or IFieldSymbol { IsStatic: false } => RootOf(access.Expression, context),
        IdentifierNameSyntax => context.SymbolOf(source) is ILocalSymbol or IParameterSymbol ? context.SymbolOf(source) : null,
        _ => null,
    };

    private static bool IsMentioned(ISymbol root, ExpressionSyntax source, SyntaxNode code, RuleContext context) => code.DescendantNodesAndSelf()
        .OfType<IdentifierNameSyntax>()
        .Where(name => !source.Span.Contains(name.Span))
        .Any(name => SymbolEqualityComparer.Default.Equals(context.SymbolOf(name), root));

    private static bool IsConcurrent(ITypeSymbol? type) => type?.ContainingNamespace?.ToDisplayString() is "System.Collections.Concurrent";
}
