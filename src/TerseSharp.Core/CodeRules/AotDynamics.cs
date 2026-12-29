using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AotDynamics
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.AotSafety, [SyntaxKind.CompilationUnit], Judge)];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (!AotScope.Modes(context).Aot || !UsesDynamic(node))
            return [];

        return
        [
            .. node.DescendantNodes()
                .OfType<BinaryExpressionSyntax>()
                .Where(sum => IsOutermost(sum) && IsDynamic(sum, context) && !AotScope.IsDeclared(sum))
                .Select(static sum => new RuleHit(
                    RuleGuards.Shown(sum) + " computes with dynamic values, which native AOT cannot do",
                    "declare the operands with a number type instead of dynamic") { At = sum }),
        ];
    }

    private static bool UsesDynamic(SyntaxNode root) =>
        root.DescendantNodes().Any(static node => node is IdentifierNameSyntax { Identifier.ValueText: "dynamic" });

    private static bool IsOutermost(BinaryExpressionSyntax sum) =>
        IsArithmetic(sum) && !(sum.Parent is BinaryExpressionSyntax outer && IsArithmetic(outer));

    private static bool IsArithmetic(BinaryExpressionSyntax sum) => sum.Kind() is SyntaxKind.AddExpression
        or SyntaxKind.SubtractExpression
        or SyntaxKind.MultiplyExpression
        or SyntaxKind.DivideExpression
        or SyntaxKind.ModuloExpression;

    private static bool IsDynamic(BinaryExpressionSyntax sum, RuleContext context)
    {
        if (context.Model is null)
            return true;

        ITypeSymbol?[] sides = [context.TypeOf(sum.Left), context.TypeOf(sum.Right)];

        return sides.Any(static side => side is { TypeKind: TypeKind.Dynamic }) && !sides.Any(static side => side is { SpecialType: SpecialType.System_String });
    }
}
