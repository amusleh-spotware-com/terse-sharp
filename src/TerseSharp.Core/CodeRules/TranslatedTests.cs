using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TranslatedTests
{
    private static readonly FrozenSet<string> FrameworkValues = FrozenSet.Create(StringComparer.Ordinal, "Length", "HasValue", "Value", "Date", "Year", "Month", "Day");

    public static bool IsOne(LambdaExpressionSyntax test, RuleContext context) =>
        test.ExpressionBody is { } body && body.DescendantNodesAndSelf().OfType<ExpressionSyntax>().All(part => IsPlain(part, context));

    private static bool IsPlain(ExpressionSyntax part, RuleContext context) => part switch
    {
        IdentifierNameSyntax name => context.SymbolOf(name) is not IPropertySymbol property || IsStored(property, context),
        InvocationExpressionSyntax { ArgumentList.Arguments.Count: 1 } call => CallSyntax.NameOf(call.Expression) is "Contains" or "StartsWith" or "EndsWith",
        PrefixUnaryExpressionSyntax sign => sign.Kind() is SyntaxKind.LogicalNotExpression or SyntaxKind.UnaryMinusExpression,
        MemberAccessExpressionSyntax or BinaryExpressionSyntax or LiteralExpressionSyntax or ParenthesizedExpressionSyntax => true,
        _ => false,
    };

    private static bool IsStored(IPropertySymbol property, RuleContext context)
    {
        if (property.ContainingNamespace.ToDisplayString().StartsWith("System", StringComparison.Ordinal))
            return FrameworkValues.Contains(property.Name);

        return !property.GetAttributes().Any(static attribute => attribute.AttributeClass is { Name: "NotMappedAttribute" })
            && !property.DeclaringSyntaxReferences.Any(declared => IsComputed(declared.GetSyntax(context.Token)));
    }

    private static bool IsComputed(SyntaxNode declared) => declared switch
    {
        PropertyDeclarationSyntax { ExpressionBody: not null } => true,
        PropertyDeclarationSyntax { AccessorList: { } list } => list.Accessors.Any(HasOwnGetter),
        _ => false,
    };

    private static bool HasOwnGetter(AccessorDeclarationSyntax accessor) =>
        accessor.IsKind(SyntaxKind.GetAccessorDeclaration) && (accessor.Body is not null || accessor.ExpressionBody is not null);
}
