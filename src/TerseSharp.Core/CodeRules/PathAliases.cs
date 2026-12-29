using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal readonly record struct PathAlias(string Path, string Other);

internal static class PathAliases
{
    private const int Steps = 2;

    public static PathAlias[] Around(SyntaxNode node) =>
    [
        .. node.FirstAncestorOrSelf<MemberDeclarationSyntax>()?.DescendantNodes().Select(Within).OfType<PathAlias>() ?? [],
        .. node.FirstAncestorOrSelf<TypeDeclarationSyntax>()?.Members.SelectMany(Initialized) ?? [],
    ];

    public static HashSet<string> Spellings(string path, PathAlias[] aliases)
    {
        var spelled = new HashSet<string>(StringComparer.Ordinal) { path };

        for (var step = 0; step < Steps; step++)
            spelled.UnionWith([.. spelled.SelectMany(held => aliases.Select(alias => Replaced(held, alias)).OfType<string>())]);

        return spelled;
    }

    private static string? Replaced(string path, PathAlias alias) =>
        path.StartsWith(alias.Path, StringComparison.Ordinal) && (path.Length == alias.Path.Length || path[alias.Path.Length] is '.')
            ? string.Concat(alias.Other, path.AsSpan(alias.Path.Length))
            : null;

    private static PathAlias? Within(SyntaxNode node) => node switch
    {
        AssignmentExpressionSyntax { Left: IdentifierNameSyntax or MemberAccessExpressionSyntax } assigned when assigned.IsKind(SyntaxKind.SimpleAssignmentExpression) && PathIn(assigned.Right) is { } path => new(path, ConventionText.PathOf(assigned.Left)),
        VariableDeclaratorSyntax { Initializer.Value: var value } declared when PathIn(value) is { } path => new(declared.Identifier.ValueText, path),
        _ => null,
    };

    private static IEnumerable<PathAlias> Initialized(MemberDeclarationSyntax member) => member switch
    {
        FieldDeclarationSyntax { Declaration.Variables: [{ Initializer.Value: var value } field] } when PathIn(value) is { } path => [new(path, field.Identifier.ValueText)],
        PropertyDeclarationSyntax { Initializer.Value: var value } property when PathIn(value) is { } path => [new(path, property.Identifier.ValueText)],
        _ => [],
    };

    private static string? PathIn(ExpressionSyntax value) => value switch
    {
        IdentifierNameSyntax or MemberAccessExpressionSyntax or ConditionalAccessExpressionSyntax => ConventionText.PathOf(value),
        BinaryExpressionSyntax { Left: var left } when value.IsKind(SyntaxKind.CoalesceExpression) => PathIn(left),
        ParenthesizedExpressionSyntax { Expression: var inner } => PathIn(inner),
        _ => null,
    };
}
