using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class Captures
{
    public static bool UsesInstance(AnonymousFunctionExpressionSyntax factory, RuleContext context) => factory.Body.DescendantNodesAndSelf().Any(node => node switch
    {
        ThisExpressionSyntax or BaseExpressionSyntax => true,
        SimpleNameSyntax name => !IsMember(name) && context.SymbolOf(name) is IFieldSymbol { IsStatic: false } or IPropertySymbol { IsStatic: false } or IMethodSymbol { IsStatic: false, MethodKind: MethodKind.Ordinary },
        _ => false,
    });

    public static ImmutableArray<ISymbol> CapturedBy(AnonymousFunctionExpressionSyntax factory, RuleContext context)
    {
        IdentifierNameSyntax[] names = [.. factory.Body.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Where(name => IsOuter(context.SymbolOf(name), factory))];

        return names.Any(IsWritten) ? [] : [.. names.Select(name => context.SymbolOf(name)).OfType<ISymbol>().Distinct(SymbolEqualityComparer.Default).OfType<ISymbol>()];
    }

    private static bool IsOuter(ISymbol? symbol, AnonymousFunctionExpressionSyntax factory) => symbol is ILocalSymbol { IsConst: false } or IParameterSymbol
        && !symbol.DeclaringSyntaxReferences.Any(declared => declared.SyntaxTree == factory.SyntaxTree && factory.Span.Contains(declared.Span));

    private static bool IsWritten(IdentifierNameSyntax name) => name.Parent switch
    {
        AssignmentExpressionSyntax assignment => assignment.Left == name,
        PostfixUnaryExpressionSyntax step => step.Kind() is SyntaxKind.PostIncrementExpression or SyntaxKind.PostDecrementExpression,
        PrefixUnaryExpressionSyntax step => step.Kind() is SyntaxKind.PreIncrementExpression or SyntaxKind.PreDecrementExpression,
        ArgumentSyntax argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None),
        _ => false,
    };

    private static bool IsMember(SimpleNameSyntax name) => name.Parent is MemberBindingExpressionSyntax || name.Parent is MemberAccessExpressionSyntax access && access.Name == name;
}
