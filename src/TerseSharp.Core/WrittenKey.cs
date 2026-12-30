using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class WrittenKey
{
    public static string Of(WrittenDeclaration declaration) => declaration.Node is BaseNamespaceDeclarationSyntax space
        ? string.Join('|', WrittenShape.Space(space), string.Join('.', SpaceName.Segments(space.Name).Take(declaration.Segment + 1)))
        : string.Join('|', WrittenShape.Space(declaration.Node), string.Join('.', declaration.Node.Ancestors().OfType<BaseTypeDeclarationSyntax>().Reverse().Select(Typed)), declaration.Name, Signature(declaration.Node));

    private static string Signature(SyntaxNode node) => node switch
    {
        MethodDeclarationSyntax method => Arity(method.TypeParameterList) + "(" + Types(method.ParameterList),
        IndexerDeclarationSyntax indexer => "[" + Types(indexer.ParameterList),
        BaseTypeDeclarationSyntax type => Typed(type),
        DelegateDeclarationSyntax type => Arity(type.TypeParameterList),
        _ => string.Empty,
    };

    private static string Typed(BaseTypeDeclarationSyntax type) => type switch
    {
        ExtensionBlockDeclarationSyntax block => "(" + block.ParameterList + Arity(block.TypeParameterList),
        TypeDeclarationSyntax declared => declared.Identifier.ValueText + Arity(declared.TypeParameterList) + Local(declared),
        _ => type.Identifier.ValueText + Local(type),
    };

    private static string Local(BaseTypeDeclarationSyntax type) => type.Modifiers.Any(SyntaxKind.FileKeyword) ? "@" + type.SyntaxTree.FilePath : string.Empty;

    private static string Types(BaseParameterListSyntax parameters) => string.Join(',', parameters.Parameters.Select(static parameter => parameter.Type?.ToString()));

    private static string Arity(TypeParameterListSyntax? parameters) => string.Create(CultureInfo.InvariantCulture, $"`{parameters?.Parameters.Count ?? 0}");
}
