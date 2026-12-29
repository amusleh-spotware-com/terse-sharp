using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SameSides
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(
            PolicyRule.SuspiciousCode,
            [
                SyntaxKind.EqualsExpression,
                SyntaxKind.NotEqualsExpression,
                SyntaxKind.LessThanExpression,
                SyntaxKind.LessThanOrEqualExpression,
                SyntaxKind.GreaterThanExpression,
                SyntaxKind.GreaterThanOrEqualExpression,
                SyntaxKind.LogicalAndExpression,
                SyntaxKind.LogicalOrExpression,
            ],
            Repeated),
    ];

    private static ImmutableArray<RuleHit> Repeated(SyntaxNode node, RuleContext context)
    {
        if (node is not BinaryExpressionSyntax test || !IsRepeat(test))
            return [];

        if (context.Model is not null && MayDiffer(ValueKinds.Unwrapped(context.TypeOf(test.Left))))
            return [];

        var fix = test.Kind() is SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression
            ? "test the other value, or drop the repeat"
            : "compare with the other value";

        return [new("both sides of " + test.OperatorToken.Text + " are " + RuleGuards.Shown(test.Left), fix)];
    }

    private static bool IsRepeat(BinaryExpressionSyntax test)
    {
        var left = ValueShapes.Bare(test.Left);

        return left is not LiteralExpressionSyntax && RuleGuards.IsRepeatable(left) && ValueShapes.Same(left, ValueShapes.Bare(test.Right));
    }

    private static bool MayDiffer(ITypeSymbol? type) =>
        type is null or ITypeParameterSymbol or { SpecialType: SpecialType.System_Single or SpecialType.System_Double } || RuleGuards.HasOwnEquality(type);
}
