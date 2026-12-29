using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class BoolReturnShape
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not IfStatementSyntax { ContainsDirectives: false } test || Returned(test.Statement) is not { } met)
            return [];

        if (Otherwise(test) != !met || Earlier(test) == met || !IsBool(test.Condition, context))
            return [];

        var value = met ? OperandSyntax.OneLine(test.Condition) : Negated(test.Condition);

        return [new("returns true and false instead of " + value, "return " + value)];
    }

    private static bool? Returned(StatementSyntax? statement) =>
        BranchOutcome.From(statement) is { Returns: true } outcome ? Truth(outcome.Value.Kind()) : null;

    private static bool? Truth(SyntaxKind kind) => kind switch
    {
        SyntaxKind.TrueLiteralExpression => true,
        SyntaxKind.FalseLiteralExpression => false,
        _ => null,
    };

    private static bool? Otherwise(IfStatementSyntax test) =>
        (test.Else?.Statement ?? StatementOrder.After(test)) is { ContainsDirectives: false } next ? Returned(next) : null;

    private static bool? Earlier(IfStatementSyntax test) => (test.Parent, StatementOrder.Before(test)) switch
    {
        (ElseClauseSyntax { Parent: IfStatementSyntax outer }, _) => Returned(outer.Statement),
        (_, IfStatementSyntax { Else: null } guard) => Returned(guard.Statement),
        _ => null,
    };

    private static bool IsBool(ExpressionSyntax condition, RuleContext context) =>
        context.Model is null || context.TypeOf(condition) is { SpecialType: SpecialType.System_Boolean };

    private static string Negated(ExpressionSyntax condition) => condition switch
    {
        PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression } negation => OperandSyntax.OneLine(OperandSyntax.Stripped(negation.Operand)),
        IdentifierNameSyntax or InvocationExpressionSyntax or MemberAccessExpressionSyntax => "!" + OperandSyntax.OneLine(condition),
        _ => "!(" + OperandSyntax.OneLine(condition) + ")",
    };
}
