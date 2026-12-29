using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CallScope
{
    public static bool RunsPerCall(ExpressionSyntax built, RuleContext context) =>
        built.Ancestors().FirstOrDefault(IsOwner) is { } owner && IsRepeated(owner) && !IsKept(built, context);

    private static bool IsOwner(SyntaxNode node) =>
        node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or AccessorDeclarationSyntax or MemberDeclarationSyntax || IsGetter(node);

    private static bool IsGetter(SyntaxNode node) => node is ArrowExpressionClauseSyntax { Parent: BasePropertyDeclarationSyntax };

    private static bool IsRepeated(SyntaxNode owner) => owner switch
    {
        MethodDeclarationSyntax method => method.Identifier.ValueText is not "Main",
        ConstructorDeclarationSyntax constructor => !constructor.Modifiers.Any(SyntaxKind.StaticKeyword),
        LocalFunctionStatementSyntax or AccessorDeclarationSyntax or OperatorDeclarationSyntax => true,
        _ => IsGetter(owner),
    };

    private static bool IsKept(ExpressionSyntax built, RuleContext context) =>
        IsHandedOut(built, context) || LocalUses.VariableOf(built) is { } variable && LocalUses.UsesOf(variable, context).Any(use => IsHandedOut(use, context));

    private static bool IsHandedOut(ExpressionSyntax value, RuleContext context) => value.Parent switch
    {
        AssignmentExpressionSyntax assignment => assignment.Right == value && context.SymbolOf(assignment.Left) is IFieldSymbol or IPropertySymbol,
        ArrowExpressionClauseSyntax arrow => arrow.Parent is not BasePropertyDeclarationSyntax,
        ReturnStatementSyntax => true,
        _ => false,
    };
}
