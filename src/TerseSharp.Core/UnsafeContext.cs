using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class UnsafeContext
{
    public static bool ForbidsAwait(SyntaxNode call) =>
        call.SyntaxTree.Options is CSharpParseOptions { LanguageVersion: var version }
        && version is not LanguageVersion.Preview
        && Encloses(call, version);

    private static bool Encloses(SyntaxNode call, LanguageVersion version) =>
        call.Ancestors().FirstOrDefault(ancestor => IsSafeIterator(ancestor, version) || IsUnsafe(ancestor)) is { } nearest
        && !IsSafeIterator(nearest, version);

    private static bool IsUnsafe(SyntaxNode node) => node switch
    {
        UnsafeStatementSyntax => true,
        MemberDeclarationSyntax member => member.Modifiers.Any(SyntaxKind.UnsafeKeyword),
        LocalFunctionStatementSyntax function => function.Modifiers.Any(SyntaxKind.UnsafeKeyword),
        _ => false,
    };

    private static bool IsSafeIterator(SyntaxNode node, LanguageVersion version) =>
        version >= LanguageVersion.CSharp13 && Body(node) is { } body && Yields(body);

    private static BlockSyntax? Body(SyntaxNode node) => node switch
    {
        BaseMethodDeclarationSyntax method => method.Body,
        LocalFunctionStatementSyntax function => function.Body,
        AccessorDeclarationSyntax accessor => accessor.Body,
        _ => null,
    };

    private static bool Yields(BlockSyntax body) =>
        body.DescendantNodes(static node => node is not (ExpressionSyntax or LocalFunctionStatementSyntax)).Any(static node => node is YieldStatementSyntax);
}
