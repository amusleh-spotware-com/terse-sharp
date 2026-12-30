using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal static class SurfaceSyntax
{
    private const string BackingField = "field";

    public static bool Same<TNode>(SyntaxList<TNode> before, SyntaxList<TNode> after)
        where TNode : SyntaxNode
    {
        if (before.Count != after.Count)
            return false;

        for (var index = 0; index < before.Count; index++)
        {
            if (!SyntaxFactory.AreEquivalent(before[index], after[index]))
                return false;
        }

        return true;
    }

    public static bool IsContainer(MemberDeclarationSyntax member) => member is BaseNamespaceDeclarationSyntax or BaseTypeDeclarationSyntax;

    public static bool IsStatic(MemberDeclarationSyntax member) => member.Modifiers.Any(SyntaxKind.StaticKeyword);

    public static bool IsConstant(MemberDeclarationSyntax member) => member.Modifiers.Any(SyntaxKind.ConstKeyword);

    public static bool IsPartial(MemberDeclarationSyntax member) => member.Modifiers.Any(SyntaxKind.PartialKeyword);

    public static string Key(MemberDeclarationSyntax container) => container switch
    {
        BaseNamespaceDeclarationSyntax space => space.Name.ToString(),
        TypeDeclarationSyntax { TypeParameterList.Parameters.Count: var arity } type => string.Create(CultureInfo.InvariantCulture, $"{type.Identifier.ValueText}`{arity}"),
        _ => Names(container).FirstOrDefault(string.Empty),
    };

    public static IEnumerable<string> Names(MemberDeclarationSyntax member) => member switch
    {
        MethodDeclarationSyntax method => [method.Identifier.ValueText],
        PropertyDeclarationSyntax property => [property.Identifier.ValueText],
        EventDeclarationSyntax declared => [declared.Identifier.ValueText],
        BaseFieldDeclarationSyntax field => field.Declaration.Variables.Select(static variable => variable.Identifier.ValueText),
        DelegateDeclarationSyntax declared => [declared.Identifier.ValueText],
        BaseTypeDeclarationSyntax type => [type.Identifier.ValueText],
        _ => [],
    };

    public static bool IsExplicit(MemberDeclarationSyntax member) =>
        member.ChildNodes().Any(static child => child is ExplicitInterfaceSpecifierSyntax);

    public static bool Stores(MemberDeclarationSyntax? member) => member switch
    {
        null => false,
        _ when IsStatic(member) || IsConstant(member) => false,
        BaseFieldDeclarationSyntax => true,
        PropertyDeclarationSyntax property => IsAutomatic(property) || property.DescendantTokens().Any(static token => token.ValueText is BackingField),
        _ => false,
    };

    private static bool IsAutomatic(PropertyDeclarationSyntax property) =>
        property.AccessorList is { } list && list.Accessors.Any(static accessor => accessor is { Body: null, ExpressionBody: null });
}
