using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class ByRefHazard
{
    public static bool Carries(SyntaxNode member, SemanticModel model) =>
        member.DescendantNodes().Any(node => IsByRefSyntax(node) || IsByRefValue(node, model));

    private static bool IsByRefSyntax(SyntaxNode node) => node switch
    {
        RefTypeSyntax or RefExpressionSyntax or LockStatementSyntax => true,
        ArgumentSyntax argument => argument.RefKindKeyword.Kind() is SyntaxKind.RefKeyword or SyntaxKind.InKeyword,
        _ => false,
    };

    private static bool IsByRefValue(SyntaxNode node, SemanticModel model) => node switch
    {
        CommonForEachStatementSyntax loop => IsRefLike(model.GetForEachStatementInfo(loop).GetEnumeratorMethod?.ReturnType),
        ExpressionSyntax expression => IsRefLike(model.GetTypeInfo(expression)) || IsByRef(model.GetSymbolInfo(expression).Symbol),
        _ => false,
    };

    private static bool IsRefLike(TypeInfo info) => IsRefLike(info.Type) || IsRefLike(info.ConvertedType);

    private static bool IsRefLike(ITypeSymbol? type) =>
        type is { IsRefLikeType: true } or ITypeParameterSymbol { AllowsRefLikeType: true };

    private static bool IsByRef(ISymbol? symbol) => symbol switch
    {
        IMethodSymbol method => method.RefKind is not RefKind.None,
        IPropertySymbol property => property.RefKind is not RefKind.None,
        ILocalSymbol local => local.IsRef,
        _ => false,
    };
}
