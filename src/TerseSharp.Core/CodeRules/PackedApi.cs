using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class PackedApi
{
    public static CodeRule Kept(CodeRule rule) => rule with
    {
        Judge = (node, context) => rule.Judge(node, context) is { IsDefaultOrEmpty: false } hits && !Shows(DeclaredAt(node, context), context) ? hits : [],
    };

    public static bool Shows(ISymbol? symbol, RuleContext context) => IsVisible(symbol) && PackedProjects.Packs(context.Project);

    private static ISymbol? DeclaredAt(SyntaxNode node, RuleContext context) => node switch
    {
        ParameterSyntax => context.DeclaredBy(node)?.ContainingSymbol,
        BaseFieldDeclarationSyntax { Declaration.Variables: [var first, ..] } => context.DeclaredBy(first),
        _ => context.DeclaredBy(node),
    };

    private static bool IsVisible(ISymbol? symbol) => symbol switch
    {
        INamedTypeSymbol type => TypeFacts.IsVisibleOutside(type),
        { DeclaredAccessibility: Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal, ContainingType: { } owner } => TypeFacts.IsVisibleOutside(owner),
        _ => false,
    };
}
