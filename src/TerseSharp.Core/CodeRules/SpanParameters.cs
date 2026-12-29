using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SpanParameters
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        PackedApi.Kept(new(PolicyRule.ModernApi, [SyntaxKind.MethodDeclaration], Copied)),
    ];

    private static ImmutableArray<RuleHit> Copied(SyntaxNode node, RuleContext context)
    {
        if (node is not MethodDeclarationSyntax { ParameterList.Parameters: [.., { Type: ArrayTypeSyntax { RankSpecifiers: [{ Rank: 1 }] } array } values] } method || !values.Modifiers.Any(SyntaxKind.ParamsKeyword))
            return [];

        if (IsCalledFromOutside(method) || method.Modifiers.Any(FixesSignature) || !OnlyReads(method, values.Identifier.ValueText))
            return [];

        if (context.Model is not null && !(IsFree(context.DeclaredBy(method)) && context.CompilesOrSkips(PolicyRule.ModernApi, LanguageFeature.ParamsSpan)))
            return [];

        return [new(RuleGuards.Shown(values) + " allocates an array per call", "params ReadOnlySpan<" + RuleGuards.Shown(array.ElementType) + "> " + values.Identifier.ValueText) { At = values }];
    }

    private static bool IsCalledFromOutside(MethodDeclarationSyntax method) =>
        method.AttributeLists.Count > 0 || method.ExplicitInterfaceSpecifier is not null || method.Identifier.ValueText is "Main";

    private static bool FixesSignature(SyntaxToken modifier) => modifier.Kind()
        is SyntaxKind.VirtualKeyword
        or SyntaxKind.OverrideKeyword
        or SyntaxKind.AbstractKeyword
        or SyntaxKind.AsyncKeyword
        or SyntaxKind.PartialKeyword
        or SyntaxKind.ExternKeyword;

    private static bool OnlyReads(MethodDeclarationSyntax method, string name)
    {
        if (((SyntaxNode?)method.Body ?? method.ExpressionBody) is not { } body || body.DescendantNodes().OfType<YieldStatementSyntax>().Any())
            return false;

        var uses = body.DescendantNodes()
            .OfType<IdentifierNameSyntax>()
            .Where(found => string.Equals(found.Identifier.ValueText, name, StringComparison.Ordinal))
            .ToArray();

        return uses.Length > 0 && uses.All(use => IsRead(use) && !SpanUses.IsCaptured(use, method));
    }

    private static bool IsRead(IdentifierNameSyntax use) => use.Parent switch
    {
        CommonForEachStatementSyntax loop => loop.Expression == use,
        MemberAccessExpressionSyntax access => access.Expression == use && access.Name.Identifier.ValueText is "Length",
        ElementAccessExpressionSyntax element => SpanUses.IsOneElement(element, use) && !MayWrite(element),
        _ => false,
    };

    private static bool MayWrite(ElementAccessExpressionSyntax element) => element.Parent switch
    {
        AssignmentExpressionSyntax write => write.Left == element,
        ArgumentSyntax argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None),
        RefExpressionSyntax or PrefixUnaryExpressionSyntax or PostfixUnaryExpressionSyntax => true,
        _ => false,
    };

    private static bool IsFree(ISymbol? declared) =>
        declared is IMethodSymbol method
        && !method.ContainingType.AllInterfaces.Any(contract => !contract.GetMembers(method.Name).IsEmpty)
        && !method.ContainingType.GetMembers(method.Name).Any(static other => other is IMethodSymbol { Parameters: [.., { IsParams: true, Type: INamedTypeSymbol }] });
}
