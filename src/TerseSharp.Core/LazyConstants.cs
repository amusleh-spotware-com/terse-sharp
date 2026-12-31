using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal sealed class LazyConstants(Document document, bool isTokenAliased)
{
    private const string Token = nameof(CancellationToken);
    private const int MaxDepth = 8;

    private SemanticModel? model;

    public async ValueTask<string?> TextAsync(ExpressionSyntax expression, CancellationToken cancellationToken) =>
        Written(expression, MaxDepth) ?? (await ModelAsync(cancellationToken).ConfigureAwait(false))?.GetConstantValue(expression, cancellationToken).Value as string;

    public async ValueTask<bool> IsTokenAsync(ParameterSyntax parameter, CancellationToken cancellationToken) =>
        IsWrittenAsToken(parameter.Type)
            ?? (await ModelAsync(cancellationToken).ConfigureAwait(false))?.GetDeclaredSymbol(parameter, cancellationToken) is { Type.Name: Token };

    private static string? Written(ExpressionSyntax expression, int depth) => expression switch
    {
        _ when depth is 0 => null,
        LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression) => literal.Token.ValueText,
        ParenthesizedExpressionSyntax inner => Written(inner.Expression, depth - 1),
        BinaryExpressionSyntax sum when sum.IsKind(SyntaxKind.AddExpression) => Written(sum.Left, depth - 1) is { } left && Written(sum.Right, depth - 1) is { } right ? left + right : null,
        IdentifierNameSyntax name when Declared(name) is { } value => Written(value, depth - 1),
        _ => null,
    };

    private static ExpressionSyntax? Declared(IdentifierNameSyntax name) => name
        .FirstAncestorOrSelf<TypeDeclarationSyntax>()?.Members
        .OfType<FieldDeclarationSyntax>()
        .Where(static field => field.Modifiers.Any(SyntaxKind.ConstKeyword))
        .SelectMany(static field => field.Declaration.Variables)
        .FirstOrDefault(variable => string.Equals(variable.Identifier.ValueText, name.Identifier.ValueText, StringComparison.Ordinal))?.Initializer?.Value;

    private bool? IsWrittenAsToken(TypeSyntax? type) => type switch
    {
        PredefinedTypeSyntax or ArrayTypeSyntax or NullableTypeSyntax { ElementType: PredefinedTypeSyntax or ArrayTypeSyntax } => false,
        IdentifierNameSyntax { Identifier.ValueText: Token } when !isTokenAliased => true,
        _ => null,
    };

    private async ValueTask<SemanticModel?> ModelAsync(CancellationToken cancellationToken) =>
        model ??= await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
}
