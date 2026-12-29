using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class IfLadderShape
{
    private const int FewestArms = 3;

    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not IfStatementSyntax start || IfLadder.From(start) is not { Arms.Length: >= FewestArms } ladder)
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return !Continues(start, context) && SwitchForm.From(ladder.Arms, ladder.Last, context) is { } form
            ? [new(string.Create(CultureInfo.InvariantCulture, $"{ladder.Arms.Length} if arms in a row test {form.Operand}"), ladder.Head + form.Text)]
            : [];
    }

    private static bool Continues(IfStatementSyntax start, RuleContext context) =>
        (start.Else, StatementOrder.Before(start)) is (null, IfStatementSyntax earlier)
        && IfLadder.IsGuard(earlier)
        && TestSameValue(earlier.Condition, start.Condition, context);

    private static bool TestSameValue(ExpressionSyntax earlier, ExpressionSyntax later, RuleContext context) =>
        TestedValue.From(earlier, context) is { } first
        && TestedValue.From(later, context) is { } second
        && OperandSyntax.AreSame(first.Operand, second.Operand);
}
