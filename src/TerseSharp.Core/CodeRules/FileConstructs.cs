using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class FileConstructs
{
    public static ImmutableArray<ConstructShape> Shapes { get; } =
    [
        ConstructShape.Plain("multipleTypesPerFile", [SyntaxKind.CompilationUnit], Crowded),
    ];

    private static ImmutableArray<RuleHit> Crowded(SyntaxNode node)
    {
        var types = node
            .DescendantNodes(static within => within is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
            .OfType<BaseTypeDeclarationSyntax>()
            .Where(static type => !type.Modifiers.Any(SyntaxKind.FileKeyword))
            .DistinctBy(static type => type.Identifier.ValueText)
            .ToArray();

        if (types is not [var first, _, ..])
            return [];

        var home = Array.Find(types, type => IsNamedAfterFile(type)) ?? first;

        return [.. types.Where(type => type != home).Select(type => new RuleHit("declares " + type.Identifier.ValueText + " beside " + home.Identifier.ValueText + " in one file", "move it to " + type.Identifier.ValueText + ".cs") { At = type })];
    }

    private static bool IsNamedAfterFile(BaseTypeDeclarationSyntax type)
    {
        var file = Path.GetFileName(type.SyntaxTree.FilePath.AsSpan());
        var end = file.IndexOf('.');

        return (end < 0 ? file : file[..end]).SequenceEqual(type.Identifier.ValueText);
    }
}
