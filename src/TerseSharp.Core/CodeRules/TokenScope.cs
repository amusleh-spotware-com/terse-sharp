using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TokenScope
{
    public static IEnumerable<ISymbol> Visible(SyntaxNode node, RuleContext context) =>
        context.Model is { } model && node.FirstAncestorOrSelf<FieldDeclarationSyntax>() is null
            ? model.LookupSymbols(node.SpanStart).Where(symbol => IsVisible(symbol, node))
            : [];

    public static bool IsCleanup(SyntaxNode node) => node.Ancestors().Any(static outer => outer switch
    {
        FinallyClauseSyntax or CatchClauseSyntax or DestructorDeclarationSyntax => true,
        MethodDeclarationSyntax method => method.Identifier.ValueText.StartsWith("Dispose", StringComparison.Ordinal),
        _ => false,
    });

    private static bool IsVisible(ISymbol symbol, SyntaxNode node) => symbol switch
    {
        ILocalSymbol => IsDeclaredBefore(symbol, node) && IsCaptured(symbol, node),
        IParameterSymbol { ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.Constructor } } => !IsInStaticCode(node),
        IParameterSymbol => IsCaptured(symbol, node),
        IFieldSymbol or IPropertySymbol => symbol.IsStatic || !IsInStaticCode(node),
        _ => false,
    };

    private static bool IsDeclaredBefore(ISymbol symbol, SyntaxNode node) =>
        symbol.DeclaringSyntaxReferences is [var reference, ..] && reference.Span.End <= node.SpanStart;

    private static bool IsCaptured(ISymbol symbol, SyntaxNode node) =>
        StaticFunctionAround(node) is not { } function || (symbol.Locations is [var location, ..] && function.Span.Contains(location.SourceSpan));

    private static bool IsInStaticCode(SyntaxNode node) =>
        StaticFunctionAround(node) is not null || node.FirstAncestorOrSelf<MemberDeclarationSyntax>()?.Modifiers.Any(SyntaxKind.StaticKeyword) is true;

    private static SyntaxNode? StaticFunctionAround(SyntaxNode node) => node.Ancestors().FirstOrDefault(static outer => outer switch
    {
        AnonymousFunctionExpressionSyntax lambda => lambda.Modifiers.Any(SyntaxKind.StaticKeyword),
        LocalFunctionStatementSyntax local => local.Modifiers.Any(SyntaxKind.StaticKeyword),
        _ => false,
    });

    public static bool IsKnownToBeSet(ISymbol symbol, ITypeSymbol type) => type.NullableAnnotation switch
    {
        NullableAnnotation.NotAnnotated => true,
        NullableAnnotation.Annotated => false,
        _ => symbol is IParameterSymbol or IFieldSymbol { IsReadOnly: true },
    };
}
