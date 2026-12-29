using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SwitchCases
{
    private const string Null = "null";

    public static string[] Left(SyntaxNode choice, INamedTypeSymbol type, RuleContext context)
    {
        HashSet<string> named = [with(StringComparer.Ordinal), .. Patterns(choice).Where(IsWhole).SelectMany(static pattern => pattern.DescendantTokens()).Select(static token => token.ValueText)];
        IEnumerable<ITypeSymbol> cases = type.IsUnion ? type.UnionCaseTypes : Derivations.ChildrenOf(type, context);
        IEnumerable<string> unsaid = type.NullableAnnotation is NullableAnnotation.Annotated && !named.Contains(Null) ? [Null] : [];

        return [.. cases.Where(one => !IsNamed(one, named) && !IsSplit(one, named, context)).Select(Shown).Order(StringComparer.Ordinal), .. unsaid];
    }

    private static IEnumerable<SyntaxNode> Patterns(SyntaxNode choice) => choice switch
    {
        SwitchExpressionSyntax expression => expression.Arms.Where(static arm => arm.WhenClause is null).Select(static arm => arm.Pattern),
        SwitchStatementSyntax statement => statement.Sections
            .SelectMany(static section => section.Labels)
            .Where(static label => label is not CasePatternSwitchLabelSyntax { WhenClause: not null }),
        _ => [],
    };

    private static bool IsWhole(SyntaxNode pattern) => !pattern
        .DescendantNodesAndSelf()
        .OfType<SubpatternSyntax>()
        .Any(static part => part.Pattern is not (VarPatternSyntax or DiscardPatternSyntax));

    private static bool IsNamed(ITypeSymbol one, HashSet<string> named) => named.Contains(one.Name) || named.Contains(Shown(one));

    private static bool IsSplit(ITypeSymbol one, HashSet<string> named, RuleContext context) =>
        one is INamedTypeSymbol { IsClosed: true } group && Derivations.ChildrenOf(group, context).Any(inner => named.Contains(inner.Name));

    private static string Shown(ITypeSymbol one) => one.ToDisplayString(NullableFlowState.NotNull, SymbolDisplayFormat.MinimallyQualifiedFormat);
}
