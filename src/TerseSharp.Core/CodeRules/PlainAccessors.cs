using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class PlainAccessors
{
    public static bool Make(PropertyDeclarationSyntax property, string field) =>
        property.AccessorList?.Accessors.All(accessor => IsPlain(OnlyExpression(accessor), field)) is true;

    private static ExpressionSyntax? OnlyExpression(AccessorDeclarationSyntax accessor) => accessor switch
    {
        { ExpressionBody.Expression: var expression } => expression,
        { Body.Statements: [ReturnStatementSyntax answer] } => answer.Expression,
        { Body.Statements: [ExpressionStatementSyntax step] } => step.Expression,
        _ => null,
    };

    private static bool IsPlain(ExpressionSyntax? expression, string field) => expression switch
    {
        IdentifierNameSyntax read => IsNamed(read, field),
        AssignmentExpressionSyntax { Left: IdentifierNameSyntax target, Right: IdentifierNameSyntax given } write => write.IsKind(SyntaxKind.SimpleAssignmentExpression) && IsNamed(target, field) && IsNamed(given, "value"),
        _ => false,
    };

    private static bool IsNamed(IdentifierNameSyntax identifier, string name) =>
        string.Equals(identifier.Identifier.ValueText, name, StringComparison.Ordinal);
}
