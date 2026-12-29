using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LifetimeHandlers
{
    public static bool KeepsOwner(ExpressionSyntax handler, RuleContext context) =>
        handler.SyntaxTree == context.Model?.SyntaxTree && Holds(handler, context);

    public static string? HandlerName(ExpressionSyntax handler) => handler switch
    {
        IdentifierNameSyntax named => named.Identifier.ValueText,
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
        BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [var wrapped] } => HandlerName(wrapped.Expression),
        _ => null,
    };

    private static bool Holds(ExpressionSyntax handler, RuleContext context) => handler switch
    {
        AnonymousFunctionExpressionSyntax => handler.DescendantNodes().Any(node => IsOwnMember(node, context)),
        BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [var wrapped] } => Holds(wrapped.Expression, context),
        MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } access => IsOwnMember(access.Name, context),
        _ => IsOwnMember(handler, context),
    };

    private static bool IsOwnMember(SyntaxNode node, RuleContext context) => node switch
    {
        ThisExpressionSyntax => true,
        IdentifierNameSyntax name when !IsLabel(name) => context.SymbolOf(name) is { IsStatic: false } symbol && IsMember(symbol),
        _ => false,
    };

    private static bool IsLabel(IdentifierNameSyntax name) => name.Parent switch
    {
        AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax } assigned => assigned.Left == name,
        NameEqualsSyntax => true,
        _ => LifetimeUses.IsMemberName(name),
    };

    private static bool IsMember(ISymbol symbol) =>
        symbol is IFieldSymbol or IPropertySymbol or IEventSymbol or IMethodSymbol { MethodKind: MethodKind.Ordinary };
}
