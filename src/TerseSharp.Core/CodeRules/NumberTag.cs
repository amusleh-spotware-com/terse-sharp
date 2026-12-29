using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class NumberTag
{
    private const string AttributeSuffix = "Attribute";

    private const string OrderArgument = "Order";

    public static NumberedMember? ReadFrom(SyntaxNode member, IReadOnlySet<string> attributes) => member switch
    {
        PropertyDeclarationSyntax property when TagOf(property.AttributeLists, attributes) is { } tag => new(property.Identifier.ValueText, tag, ConventionText.Plain(property.Type), member),
        FieldDeclarationSyntax { Declaration: { Variables: [var field], Type: var type } } declared when TagOf(declared.AttributeLists, attributes) is { } tag => new(field.Identifier.ValueText, tag, ConventionText.Plain(type), member),
        ParameterSyntax { Type: { } type } parameter when TagOf(parameter.AttributeLists, attributes) is { } tag => new(parameter.Identifier.ValueText, tag, ConventionText.Plain(type), member),
        _ => null,
    };

    public static long? Parse(ExpressionSyntax written) => written switch
    {
        LiteralExpressionSyntax { Token.Value: int number } => number,
        LiteralExpressionSyntax { Token.Value: uint number } => number,
        LiteralExpressionSyntax { Token.Value: long number } => number,
        PrefixUnaryExpressionSyntax { Operand: var operand } when written.IsKind(SyntaxKind.UnaryMinusExpression) => -Parse(operand),
        _ => null,
    };

    public static string NameOf(AttributeSyntax attribute) => Stem(attribute.Name switch
    {
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax aliased => aliased.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        var other => other.ToString(),
    });

    public static string Stem(string name) => name.EndsWith(AttributeSuffix, StringComparison.Ordinal) ? name[..^AttributeSuffix.Length] : name;

    private static string? TagOf(SyntaxList<AttributeListSyntax> lists, IReadOnlySet<string> attributes) => lists
        .SelectMany(static list => list.Attributes)
        .Where(attribute => attributes.Contains(NameOf(attribute)))
        .Select(NumberOf)
        .FirstOrDefault(static tag => tag is not null);

    private static string? NumberOf(AttributeSyntax attribute) => attribute.ArgumentList?.Arguments
        .Where(static argument => argument.NameEquals is null or { Name.Identifier.ValueText: OrderArgument })
        .Select(static argument => Parse(argument.Expression)?.ToString(CultureInfo.InvariantCulture))
        .FirstOrDefault();
}
