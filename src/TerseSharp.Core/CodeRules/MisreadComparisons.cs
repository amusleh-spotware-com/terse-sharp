using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class MisreadComparisons
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.IgnoredOrWrongValue, [SyntaxKind.GreaterThanExpression, SyntaxKind.LessThanExpression], Position),
        new(PolicyRule.IgnoredOrWrongValue, [SyntaxKind.EqualsExpression, SyntaxKind.NotEqualsExpression], Addresses),
    ];

    private static ImmutableArray<RuleHit> Position(SyntaxNode node, RuleContext context)
    {
        if (node is not BinaryExpressionSyntax test || Searched(test) is not { } search)
            return [];

        if (context.Model is not null && (!SearchesFromStart(context.SymbolOf(search)) || MayBeSeparator(search, context)))
            return [];

        var shown = RuleGuards.Shown(search);

        return [new(shown + " > 0 misses a match at position 0", shown + " >= 0") { Advisory = true }];
    }

    private static InvocationExpressionSyntax? Searched(BinaryExpressionSyntax test)
    {
        var (value, bound) = test.IsKind(SyntaxKind.GreaterThanExpression) ? (test.Left, test.Right) : (test.Right, test.Left);

        return bound is LiteralExpressionSyntax { Token.Value: 0 } && ValueShapes.Bare(value) is InvocationExpressionSyntax call && ValueShapes.CalledName(call) is "IndexOf"
            ? call
            : null;
    }

    private static bool SearchesFromStart(ISymbol? symbol) =>
        symbol is IMethodSymbol method
        && ValueKinds.IsSystem(method)
        && method.Parameters.All(static parameter => parameter.Name is not ("startIndex" or "index"));

    private static bool MayBeSeparator(InvocationExpressionSyntax search, RuleContext context) =>
        context.SymbolOf(search)?.ContainingType is { } owner
        && RuleGuards.FullName(owner) is "System.String" or "System.MemoryExtensions"
        && !IsWord(context.ConstantOf(search.ArgumentList.Arguments[0].Expression).Value);

    private static bool IsWord(object? needle) => needle switch
    {
        null => false,
        char letter => char.IsLetterOrDigit(letter),
        string text => text.Any(char.IsLetterOrDigit),
        _ => true,
    };

    private static ImmutableArray<RuleHit> Addresses(SyntaxNode node, RuleContext context)
    {
        if (node is not BinaryExpressionSyntax test || IsPlainLiteral(test.Left) || IsPlainLiteral(test.Right))
            return [];

        var textFirst = IsText(test.Left, context);

        if (context.Model is not null && (textFirst == IsText(test.Right, context) || !IsSpanOperator(context.SymbolOf(test))))
            return [];

        var (span, text) = textFirst ? (test.Right, test.Left) : (test.Left, test.Right);
        var negation = test.IsKind(SyntaxKind.NotEqualsExpression) ? "!" : "";

        return [new(RuleGuards.Shown(test) + " compares memory addresses, not text", negation + OperandSyntax.Primary(span) + ".SequenceEqual(" + RuleGuards.Shown(text) + ")")];
    }

    private static bool IsPlainLiteral(ExpressionSyntax side) => side is LiteralExpressionSyntax && !side.IsKind(SyntaxKind.StringLiteralExpression);

    private static bool IsText(ExpressionSyntax side, RuleContext context) => context.TypeOf(side) is { SpecialType: SpecialType.System_String };

    private static bool IsSpanOperator(ISymbol? symbol) =>
        symbol is IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator } method && RuleGuards.FullName(method.ContainingType) is "System.ReadOnlySpan`1" or "System.Span`1";
}
