using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class NameWrites
{
    public static ExpressionSyntax? TargetOf(SyntaxNode node) => node switch
    {
        AssignmentExpressionSyntax { Parent: not InitializerExpressionSyntax } assignment => assignment.Left,
        PrefixUnaryExpressionSyntax step when step.Kind() is SyntaxKind.PreIncrementExpression or SyntaxKind.PreDecrementExpression => step.Operand,
        PostfixUnaryExpressionSyntax step when step.Kind() is SyntaxKind.PostIncrementExpression or SyntaxKind.PostDecrementExpression => step.Operand,
        _ => null,
    };

    public static ExpressionSyntax? HandedBy(SyntaxNode node) =>
        node is ArgumentSyntax argument && argument.RefKindKeyword.Kind() is SyntaxKind.RefKeyword or SyntaxKind.OutKeyword ? argument.Expression : null;

    public static bool IsNamed(ExpressionSyntax? target, string name) =>
        target is IdentifierNameSyntax named && string.Equals(named.Identifier.ValueText, name, StringComparison.Ordinal);

    public static string? OwnMember(ExpressionSyntax? target) => target switch
    {
        IdentifierNameSyntax named => named.Identifier.ValueText,
        MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } own => own.Name.Identifier.ValueText,
        _ => null,
    };

    public static IEnumerable<ExpressionSyntax> Changed(SyntaxNode scope) => scope
        .DescendantNodes()
        .Select(static node => TargetOf(node) ?? HandedBy(node))
        .OfType<ExpressionSyntax>()
        .Where(static target => !IsConstruction(target));

    public static bool ChangesMember(SyntaxNode scope, string name) =>
        Changed(scope).Any(target => string.Equals(CallSyntax.NameOf(target), name, StringComparison.Ordinal));

    public static bool IsLoop(SyntaxNode node) => node is ForStatementSyntax or CommonForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax;

    private static bool IsConstruction(ExpressionSyntax target) =>
        OwnMember(target) is not null && target.Ancestors().Any(static ancestor => ancestor is ConstructorDeclarationSyntax || ancestor.IsKind(SyntaxKind.InitAccessorDeclaration));
}

internal static class NewValue
{
    public static string Text(SyntaxNode write, string name)
    {
        var value = Assigned(write, name);

        return GuardOf(write) is { } guard ? $"{RuleGuards.Shown(guard.Condition)} ? {value} : {name}" : value;
    }

    private static string Assigned(SyntaxNode write, string name) => write switch
    {
        AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression } simple => RuleGuards.Shown(simple.Right),
        AssignmentExpressionSyntax compound => $"{name} {compound.OperatorToken.ValueText.TrimEnd('=')} {Operand(compound.Right)}",
        _ => name + (write.Kind() is SyntaxKind.PreIncrementExpression or SyntaxKind.PostIncrementExpression ? " + 1" : " - 1"),
    };

    private static string Operand(ExpressionSyntax right) =>
        right is BinaryExpressionSyntax or ConditionalExpressionSyntax or AnonymousFunctionExpressionSyntax ? "(" + RuleGuards.Shown(right) + ")" : RuleGuards.Shown(right);

    private static IfStatementSyntax? GuardOf(SyntaxNode write) => write.Parent switch
    {
        ExpressionStatementSyntax { Parent: IfStatementSyntax { Else: null, Parent: not ElseClauseSyntax } direct } => direct,
        ExpressionStatementSyntax { Parent: BlockSyntax { Statements.Count: 1, Parent: IfStatementSyntax { Else: null, Parent: not ElseClauseSyntax } braced } } => braced,
        _ => null,
    };
}
