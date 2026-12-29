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

        return IsEmpty(forgiven.Operand)
            ? [new("writes " + RuleGuards.Shown(forgiven) + " where null is not allowed", "declare the target nullable and test it where it is read")]
            : [new("asserts with ! that " + RuleGuards.Shown(forgiven.Operand) + " is not null", Tested(RuleGuards.Shown(forgiven.Operand), context))];
    }

    private static bool IsMemberDefault(PostfixUnaryExpressionSyntax forgiven) =>
        IsEmpty(forgiven.Operand) && forgiven.Parent is EqualsValueClauseSyntax { Parent: { } declared } && IsMember(declared);

    private static bool IsMember(SyntaxNode declared) =>
        declared is PropertyDeclarationSyntax or VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax };

    private static bool IsEmpty(ExpressionSyntax operand) =>
        operand is DefaultExpressionSyntax || operand.Kind() is SyntaxKind.NullLiteralExpression or SyntaxKind.DefaultLiteralExpression;

    private static string Tested(string operand, RuleContext context) => context.Compiles(LanguageFeature.RelationalPattern)
        ? "if (" + operand + " is not { } value) return or throw, then use value"
        : "if (!(" + operand + " is { } value)) return or throw, then use value";
}
