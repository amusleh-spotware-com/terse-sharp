using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ParameterScope
{
    public static SyntaxNode? Body(ParameterSyntax parameter) => IsHandedBack(parameter) ? null : Function(parameter);

    public static SyntaxNode? MethodBody(ParameterSyntax parameter) =>
        parameter.Modifiers.Any(SyntaxKind.ThisKeyword) || Body(parameter) is AnonymousFunctionExpressionSyntax ? null : Body(parameter);

    public static bool IsHandedBack(ParameterSyntax parameter) =>
        parameter.Modifiers.Any(SyntaxKind.RefKeyword) || parameter.Modifiers.Any(SyntaxKind.OutKeyword);

    public static bool Names(ExpressionSyntax? target, ParameterSyntax parameter, RuleContext context) =>
        target is not null && NameWrites.IsNamed(target, parameter.Identifier.ValueText) && IsSame(target, parameter, context);

    private static bool IsSame(ExpressionSyntax target, ParameterSyntax parameter, RuleContext context) =>
        context.Model is null || SymbolEqualityComparer.Default.Equals(context.SymbolOf(target), context.DeclaredBy(parameter));

    private static SyntaxNode? Function(ParameterSyntax parameter)
    {
        var owner = parameter.Parent is BaseParameterListSyntax list ? list.Parent : parameter.Parent;

        return owner is BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax or IndexerDeclarationSyntax ? owner : null;
    }
}
