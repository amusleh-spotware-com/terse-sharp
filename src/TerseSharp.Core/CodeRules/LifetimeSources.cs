using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LifetimeSources
{
    public static bool IsReceived(ExpressionSyntax source, RuleContext context) => context.SymbolOf(Root(source)) switch
    {
        IParameterSymbol { ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.Ordinary } } => true,
        IFieldSymbol { IsStatic: false } field => LifetimeScope.Owner(source) is { } owner && IsGiven(field.Name, owner, context),
        _ => false,
    };

    private static ExpressionSyntax Root(ExpressionSyntax source) => source switch
    {
        MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } => source,
        MemberAccessExpressionSyntax access => Root(access.Expression),
        InvocationExpressionSyntax call => Root(call.Expression),
        ParenthesizedExpressionSyntax wrapped => Root(wrapped.Expression),
        _ => source,
    };

    private static bool IsGiven(string name, TypeDeclarationSyntax owner, RuleContext context) =>
        LifetimeScope.Named([owner], name).Any(use => IsParameter(LifetimeField.Assigned(use), context))
        || owner.DescendantNodes()
            .OfType<VariableDeclaratorSyntax>()
            .Any(declared => string.Equals(declared.Identifier.ValueText, name, StringComparison.Ordinal) && IsParameter(declared.Initializer?.Value, context));

    private static bool IsParameter(ExpressionSyntax? value, RuleContext context) => value switch
    {
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } checkedValue => IsParameter(checkedValue.Left, context),
        IdentifierNameSyntax name => context.SymbolOf(name) is IParameterSymbol,
        _ => false,
    };
}
