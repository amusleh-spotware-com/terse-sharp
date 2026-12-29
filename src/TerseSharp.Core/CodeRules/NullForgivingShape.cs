using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class NullForgivingShape
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not PostfixUnaryExpressionSyntax forgiven || IsMemberDefault(forgiven))
            return [];

        if (context.IsTest || RuleGuards.IsInQuery(node, context))
            return [];

        return IsEmpty(forgiven.Operand) || forgiven.Parent is ArgumentSyntax { RefKindKeyword.RawKind: not 0 }
            ? [new("writes " + RuleGuards.Shown(forgiven) + " where null is not allowed", NullForgivingFix.ForTarget(forgiven, context))]
            : [NullForgivingFix.HiddenItem(forgiven.Operand, context) ?? new("asserts with ! that " + RuleGuards.Shown(forgiven.Operand) + " is not null", NullForgivingFix.ForValue(forgiven, context))];
    }

    private static bool IsMemberDefault(PostfixUnaryExpressionSyntax forgiven) => IsEmpty(forgiven.Operand) && forgiven.Parent switch
    {
        EqualsValueClauseSyntax { Parent: { } declared } => IsMember(declared),
        AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax } => true,
        _ => false,
    };

    private static bool IsMember(SyntaxNode declared) =>
        declared is PropertyDeclarationSyntax or VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax };

    private static bool IsEmpty(ExpressionSyntax operand) =>
        operand is DefaultExpressionSyntax || operand.Kind() is SyntaxKind.NullLiteralExpression or SyntaxKind.DefaultLiteralExpression;
}
