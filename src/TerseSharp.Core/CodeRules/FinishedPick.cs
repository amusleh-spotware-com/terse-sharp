using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed record FinishedPick(string Done, IdentifierNameSyntax Tasks, InvocationExpressionSyntax Call)
{
    public static FinishedPick? FirstIn(BlockSyntax body) => body.Statements
        .OfType<LocalDeclarationStatementSyntax>()
        .SelectMany(static statement => statement.Declaration.Variables)
        .Select(MadeBy)
        .FirstOrDefault(static pick => pick is not null);

    public IEnumerable<IdentifierNameSyntax> TasksIn(SyntaxNode node) => node.DescendantNodesAndSelf()
        .OfType<IdentifierNameSyntax>()
        .Where(name => IsNamed(name, Tasks.Identifier.ValueText));

    public bool IsRemovedBy(StatementSyntax statement) =>
        statement is ExpressionStatementSyntax
        {
            Expression: InvocationExpressionSyntax
            {
                Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Remove", Expression: IdentifierNameSyntax list },
                ArgumentList.Arguments: [{ Expression: IdentifierNameSyntax done }],
            },
        }
        && IsNamed(list, Tasks.Identifier.ValueText)
        && IsNamed(done, Done);

    private static FinishedPick? MadeBy(VariableDeclaratorSyntax variable) =>
        variable.Initializer?.Value is AwaitExpressionSyntax awaited
        && CallSyntax.Unwrapped(awaited.Expression) is InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: IdentifierNameSyntax tasks }] } call
        && CallSyntax.NameOf(call.Expression) is nameof(Task.WhenAny)
            ? new(variable.Identifier.ValueText, tasks, call)
            : null;

    private static bool IsNamed(IdentifierNameSyntax name, string text) => string.Equals(name.Identifier.ValueText, text, StringComparison.Ordinal);
}
