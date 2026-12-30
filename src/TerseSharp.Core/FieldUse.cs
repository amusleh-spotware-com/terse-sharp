using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

[Flags]
internal enum FieldUse
{
    None = 0,
    Read = 1,
    Write = 2,
    Unprovable = 4,
}

internal static class FieldUses
{
    public static FieldUse Of(IdentifierNameSyntax name)
    {
        ExpressionSyntax used = name.Parent is MemberAccessExpressionSyntax access && access.Name == name ? access : name;

        while (used.Parent is ParenthesizedExpressionSyntax wrapped)
            used = wrapped;

        return used.Parent switch
        {
            AssignmentExpressionSyntax assignment => Assigned(assignment, used),
            ArgumentSyntax argument => Passed(argument),
            PrefixUnaryExpressionSyntax prefix => prefix.IsKind(SyntaxKind.LogicalNotExpression) || prefix.IsKind(SyntaxKind.UnaryMinusExpression) ? FieldUse.Read : FieldUse.None,
            MemberAccessExpressionSyntax receiver => IsReadThrough(receiver) ? FieldUse.Read : FieldUse.None,
            ElementAccessExpressionSyntax receiver => IsReadThrough(receiver) ? FieldUse.Read : FieldUse.None,
            PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.PostIncrementExpression) || postfix.IsKind(SyntaxKind.PostDecrementExpression) => FieldUse.Write,
            { } parent when IsPlainRead(parent) => FieldUse.Read,
            _ => FieldUse.None,
        };
    }

    private static bool IsPlainRead(SyntaxNode? parent) => parent is
        ReturnStatementSyntax or ArrowExpressionClauseSyntax or EqualsValueClauseSyntax or BinaryExpressionSyntax or AwaitExpressionSyntax
        or IfStatementSyntax or WhileStatementSyntax or ConditionalExpressionSyntax or ConditionalAccessExpressionSyntax or IsPatternExpressionSyntax
        or SwitchExpressionSyntax or SwitchStatementSyntax or InterpolationSyntax or ForEachStatementSyntax or InvocationExpressionSyntax
        or ThrowStatementSyntax or CastExpressionSyntax or ExpressionElementSyntax or SpreadElementSyntax or LockStatementSyntax or YieldStatementSyntax;

    private static FieldUse Assigned(AssignmentExpressionSyntax assignment, ExpressionSyntax used) => (assignment.Left == used, assignment.Kind()) switch
    {
        (false, _) => FieldUse.Read,
        (true, SyntaxKind.SimpleAssignmentExpression) when assignment.Parent is not InitializerExpressionSyntax => FieldUse.Write,
        _ => FieldUse.None,
    };

    private static FieldUse Passed(ArgumentSyntax argument) => (argument.RefKindKeyword.Kind(), argument.Parent) switch
    {
        (SyntaxKind.None, BracketedArgumentListSyntax) => FieldUse.Read,
        (SyntaxKind.None, ArgumentListSyntax { Parent: not InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } } }) => FieldUse.Read,
        (SyntaxKind.OutKeyword, ArgumentListSyntax) => FieldUse.Write,
        (SyntaxKind.RefKeyword, ArgumentListSyntax) => FieldUse.Read | FieldUse.Write,
        _ => FieldUse.None,
    };

    private static bool IsReadThrough(ExpressionSyntax receiver)
    {
        SyntaxNode outer = receiver;

        while (outer.Parent is MemberAccessExpressionSyntax or ParenthesizedExpressionSyntax)
            outer = outer.Parent;

        return outer.Parent switch
        {
            ArgumentSyntax argument => Passed(argument) is FieldUse.Read,
            AssignmentExpressionSyntax assignment => assignment.Right == outer,
            var parent => IsPlainRead(parent),
        };
    }
}
