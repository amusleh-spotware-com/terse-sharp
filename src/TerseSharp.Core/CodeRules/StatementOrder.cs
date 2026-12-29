using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class StatementOrder
{
    public static StatementSyntax? Before(StatementSyntax statement) => Beside(statement, -1);

    public static StatementSyntax? After(StatementSyntax statement) => Beside(statement, 1);

    public static IEnumerable<StatementSyntax> From(StatementSyntax statement)
    {
        for (var current = statement; current is not null; current = After(current))
            yield return current;
    }

    private static StatementSyntax? Beside(StatementSyntax statement, int step)
    {
        var siblings = Siblings(statement);
        var index = siblings.IndexOf(statement) + step;

        return index >= 0 && index < siblings.Count ? siblings[index] : null;
    }

    private static SyntaxList<StatementSyntax> Siblings(StatementSyntax statement) => statement.Parent switch
    {
        BlockSyntax block => block.Statements,
        SwitchSectionSyntax section => section.Statements,
        _ => default,
    };
}
