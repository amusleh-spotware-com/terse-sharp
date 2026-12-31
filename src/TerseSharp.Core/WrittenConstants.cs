using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal readonly record struct NamedInteger(string Name, int Value);

internal static class WrittenConstants
{
    public static TypeDeclarationSyntax? TypeIn(SyntaxNode root, string space, string name) => root
        .DescendantNodes(static node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
        .OfType<TypeDeclarationSyntax>()
        .FirstOrDefault(type => type.TypeParameterList is null
            && string.Equals(type.Identifier.ValueText, name, StringComparison.Ordinal)
            && string.Equals(Space(type), space, StringComparison.Ordinal));

    public static NamedInteger[]? IntegersOf(TypeDeclarationSyntax type)
    {
        FieldDeclarationSyntax[] constants = [.. type.Members.OfType<FieldDeclarationSyntax>().Where(static field => field.Modifiers.Any(SyntaxKind.ConstKeyword))];
        VariableDeclaratorSyntax[] integers = [.. constants.Where(IsInteger).SelectMany(static field => field.Declaration.Variables)];

        return !type.Modifiers.Any(SyntaxKind.PartialKeyword)
            && Array.TrueForAll(constants, static field => field.Declaration.Type is PredefinedTypeSyntax)
            && Array.TrueForAll(integers, static variable => Literal(variable) is not null)
                ? Array.ConvertAll(integers, static variable => new NamedInteger(variable.Identifier.ValueText, Literal(variable) ?? 0))
                : null;
    }

    private static bool IsInteger(FieldDeclarationSyntax field) =>
        field.Declaration.Type is PredefinedTypeSyntax { Keyword: var keyword } && keyword.IsKind(SyntaxKind.IntKeyword);

    private static int? Literal(VariableDeclaratorSyntax variable) =>
        variable.Initializer?.Value is LiteralExpressionSyntax { Token.Value: int value } ? value : null;

    private static string Space(TypeDeclarationSyntax type) =>
        string.Join('.', type.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(static space => space.Name.ToString()));
}
