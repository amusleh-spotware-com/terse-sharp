using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed record BranchArm(ExpressionSyntax Condition, ExpressionSyntax Result);

internal sealed record BranchOutcome(string Head, ExpressionSyntax Value)
{
    private const string ReturnHead = "return ";

    private const string ThrowHead = "throw ";

    public bool Returns => Head is ReturnHead;

    public bool Throws => Head is ThrowHead;

    public string Text => (Throws ? ThrowHead : "") + RuleGuards.Shown(Value);

    public static BranchOutcome? From(StatementSyntax? statement) => Only(statement) switch
    {
        ReturnStatementSyntax { Expression: { } value } => new(ReturnHead, value),
        ThrowStatementSyntax { Expression: { } error } => new(ThrowHead, error),
        ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax assigned } when IsPlain(assigned) => new(assigned.Left + " = ", assigned.Right),
        _ => null,
    };

    private static StatementSyntax? Only(StatementSyntax? statement) =>
        statement is BlockSyntax { Statements: [var only] } ? only : statement;

    private static bool IsPlain(AssignmentExpressionSyntax assigned) =>
        assigned.IsKind(SyntaxKind.SimpleAssignmentExpression)
        && assigned.Left is IdentifierNameSyntax { Identifier.ValueText: not "_" } or MemberAccessExpressionSyntax or ElementAccessExpressionSyntax
        && RuleGuards.IsRepeatable(assigned.Left);
}
