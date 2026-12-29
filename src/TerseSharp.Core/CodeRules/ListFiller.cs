using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ListFiller
{
    public static ForEachStatementSyntax? After(LocalDeclarationStatementSyntax declaration, string list)
    {
        if (declaration.Parent is not BlockSyntax block)
            return null;

        StatementSyntax[] later = [.. block.Statements.SkipWhile(statement => statement != declaration).Skip(1)];
        var position = Array.FindIndex(later, statement => Mentions(statement, list) > 0);

        return later.ElementAtOrDefault(position) is ForEachStatementSyntax loop && AddsEachItem(loop, list) && IsUntouched(loop.Expression, later.Take(position)) ? loop : null;
    }

    private static bool IsUntouched(ExpressionSyntax source, IEnumerable<StatementSyntax> between) =>
        RootOf(source) is { } root && !between.Any(statement => Mentions(statement, root) > 0);

    private static string? RootOf(ExpressionSyntax source) => source switch
    {
        IdentifierNameSyntax name => name.Identifier.ValueText,
        MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } access => access.Name.Identifier.ValueText,
        MemberAccessExpressionSyntax access => RootOf(access.Expression),
        _ => null,
    };

    private static bool AddsEachItem(ForEachStatementSyntax loop, string list) =>
        Mentions(loop, list) is 1 && StatementsOf(loop.Statement).Any(statement => IsAdd(statement, list)) && !loop.Statement.DescendantNodesAndSelf().Any(IsJump);

    private static SyntaxList<StatementSyntax> StatementsOf(StatementSyntax body) => body is BlockSyntax block ? block.Statements : [body];

    private static bool IsAdd(StatementSyntax statement, string list) =>
        statement is ExpressionStatementSyntax { Expression: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Add", Expression: IdentifierNameSyntax target } } }
        && string.Equals(target.Identifier.ValueText, list, StringComparison.Ordinal);

    private static bool IsJump(SyntaxNode node) => node is ContinueStatementSyntax or BreakStatementSyntax or ReturnStatementSyntax or GotoStatementSyntax or YieldStatementSyntax;

    private static int Mentions(SyntaxNode node, string name) =>
        node.DescendantTokens().Count(token => token.IsKind(SyntaxKind.IdentifierToken) && string.Equals(token.ValueText, name, StringComparison.Ordinal));
}
