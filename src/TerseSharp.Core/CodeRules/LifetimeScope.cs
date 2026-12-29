using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LifetimeScope
{
    public static ImmutableArray<RuleHit> Candidate { get; } = [new("", "")];

    public static SyntaxNode? Function(SyntaxNode node) => node.Ancestors().FirstOrDefault(IsBoundary) switch
    {
        BaseFieldDeclarationSyntax or TypeDeclarationSyntax => null,
        PropertyDeclarationSyntax { Initializer: { } initial } when initial.Span.Contains(node.SpanStart) => null,
        var function => function,
    };

    public static TypeDeclarationSyntax? Owner(SyntaxNode node) => node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();

    public static ImmutableArray<SyntaxNode> Parts(TypeDeclarationSyntax owner, RuleContext context) =>
        context.DeclaredBy(owner) is INamedTypeSymbol { DeclaringSyntaxReferences: { Length: > 1 } references }
            ? [.. references.Select(reference => reference.GetSyntax(context.Token))]
            : [owner];

    public static IEnumerable<IdentifierNameSyntax> Named(IEnumerable<SyntaxNode> scopes, string name) => scopes
        .SelectMany(static scope => scope.DescendantNodesAndSelf())
        .OfType<IdentifierNameSyntax>()
        .Where(reference => string.Equals(reference.Identifier.ValueText, name, StringComparison.Ordinal));

    public static ExpressionSyntax Whole(ExpressionSyntax expression) => expression.Parent switch
    {
        MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } qualified when qualified.Name == expression => Whole(qualified),
        ParenthesizedExpressionSyntax wrapped => Whole(wrapped),
        PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } forgiven => Whole(forgiven),
        _ => expression,
    };

    public static string TypeName(TypeSyntax type) => type switch
    {
        NullableTypeSyntax nullable => TypeName(nullable.ElementType),
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax aliased => aliased.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => "",
    };

    public static bool MayCreate(BaseObjectCreationExpressionSyntax created, params ReadOnlySpan<string> names) =>
        created is not ObjectCreationExpressionSyntax { Type: var type } || names.Contains(TypeName(type));

    public static bool IsPrivate(FieldDeclarationSyntax field) =>
        !field.Modifiers.Any(static modifier => modifier.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.InternalKeyword or SyntaxKind.ProtectedKeyword);

    private static bool IsBoundary(SyntaxNode node) => node
        is BaseMethodDeclarationSyntax or AccessorDeclarationSyntax or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax
        or BasePropertyDeclarationSyntax or BaseFieldDeclarationSyntax or TypeDeclarationSyntax;
}
