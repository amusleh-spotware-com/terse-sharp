using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal readonly record struct LambdaParts(string Parameter, ExpressionSyntax Body)
{
    public bool ReturnsItsItem => IsItem(Body);

    public static LambdaParts? From(ExpressionSyntax expression) => expression switch
    {
        SimpleLambdaExpressionSyntax { ExpressionBody: { } body } lambda => new(lambda.Parameter.Identifier.ValueText, body),
        ParenthesizedLambdaExpressionSyntax { ExpressionBody: { } body, ParameterList.Parameters: [var parameter] } => new(parameter.Identifier.ValueText, body),
        _ => null,
    };

    public bool Reads(string member) => Body is MemberAccessExpressionSyntax access
        && IsItem(access.Expression)
        && string.Equals(access.Name.Identifier.ValueText, member, StringComparison.Ordinal);

    public bool IsItem(ExpressionSyntax expression) =>
        expression is IdentifierNameSyntax name && string.Equals(name.Identifier.ValueText, Parameter, StringComparison.Ordinal);
}
