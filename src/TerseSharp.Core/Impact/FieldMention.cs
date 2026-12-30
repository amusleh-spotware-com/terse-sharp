using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

[Flags]
internal enum FieldAccess
{
    None = 0,
    Read = 1,
    Written = 2,
    MayRead = 4,
    MayWrite = 8,
}

internal static class FieldMention
{
    private const FieldAccess Reading = FieldAccess.Read | FieldAccess.MayRead;
    private const FieldAccess Writing = FieldAccess.Written | FieldAccess.MayWrite | FieldAccess.MayRead;
    private const FieldAccess Unknown = FieldAccess.MayRead | FieldAccess.MayWrite;

    public static FieldAccess Of(IdentifierNameSyntax name, ITypeSymbol type)
    {
        var used = Accessed(name);

        return used.Parent switch
        {
            AssignmentExpressionSyntax assignment when assignment.Left == used => assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) ? Writing : Unknown,
            MemberAccessExpressionSyntax or ElementAccessExpressionSyntax => type.IsReferenceType ? Reading : Unknown,
            ArgumentSyntax argument => IsPassed(argument) ? Reading : Unknown,
            PrefixUnaryExpressionSyntax or PostfixUnaryExpressionSyntax or RefExpressionSyntax => Unknown,
            var parent => IsValue(parent) ? Reading : Unknown,
        };
    }

    private static ExpressionSyntax Accessed(IdentifierNameSyntax name)
    {
        ExpressionSyntax used = name.Parent is MemberAccessExpressionSyntax access && access.Name == name ? access : name;

        while (used.Parent is ParenthesizedExpressionSyntax || used.Parent.IsKind(SyntaxKind.SuppressNullableWarningExpression))
            used = (ExpressionSyntax)used.Parent;

        return used;
    }

    private static bool IsPassed(ArgumentSyntax argument) =>
        argument is { RefKindKeyword.RawKind: 0, Parent: ArgumentListSyntax { Parent: var call } }
        && call is not InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } };

    private static bool IsValue(SyntaxNode? parent) =>
        parent is AssignmentExpressionSyntax or BinaryExpressionSyntax or ConditionalExpressionSyntax or ConditionalAccessExpressionSyntax
            or EqualsValueClauseSyntax or ArrowExpressionClauseSyntax or CastExpressionSyntax or AwaitExpressionSyntax or IsPatternExpressionSyntax
            or SwitchExpressionSyntax or SwitchExpressionArmSyntax or InterpolationSyntax or ExpressionElementSyntax or SpreadElementSyntax
            || IsStatement(parent);

    private static bool IsStatement(SyntaxNode? parent) =>
        parent is ReturnStatementSyntax or YieldStatementSyntax or IfStatementSyntax or WhileStatementSyntax or DoStatementSyntax
            or SwitchStatementSyntax or ThrowStatementSyntax or LockStatementSyntax or ForEachStatementSyntax;
}
