using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CaughtValue
{
    public static bool IsRead(CatchClauseSyntax clause) => Mentions(clause).Any();

    public static bool IsUsedWhole(CatchClauseSyntax clause) => Mentions(clause).Any(static caught => !LostCauseShape.IsPlainRead(caught));

    public static bool IsHandedOver(CatchClauseSyntax clause) => Mentions(clause).Any(Travels);

    public static bool MayRethrow(CatchClauseSyntax clause) => clause.Block.ContainsDirectives
        || ExceptionSyntax.Within(clause.Block).Any(static node => node is ThrowStatementSyntax { Expression: null });

    private static IEnumerable<IdentifierNameSyntax> Mentions(CatchClauseSyntax clause)
    {
        var name = clause.Declaration?.Identifier.ValueText ?? "";

        return clause.Block
            .DescendantNodes()
            .OfType<IdentifierNameSyntax>()
            .Where(found => name.Length > 0 && string.Equals(found.Identifier.ValueText, name, StringComparison.Ordinal));
    }

    private static bool Travels(IdentifierNameSyntax caught) =>
        caught.Parent is ArgumentSyntax or AssignmentExpressionSyntax or ReturnStatementSyntax
        && caught.Ancestors().First(IsDestination) switch
        {
            ReturnStatementSyntax or InvocationExpressionSyntax => true,
            AssignmentExpressionSyntax { Left: not IdentifierNameSyntax { Identifier.ValueText: "_" } } assignment => assignment.Left != caught,
            _ => false,
        };

    private static bool IsDestination(SyntaxNode node) => node is StatementSyntax or AssignmentExpressionSyntax
        || (node is InvocationExpressionSyntax call && call.Expression.GetLastToken().ValueText is "Add" or "Invoke");
}
