using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TokenReach
{
    public static string? From(SyntaxNode node, RuleContext context) => Nearest(node, context)?.Expression;

    public static bool HasAny(SyntaxNode node, RuleContext context) => Near(node, context) is not [];

    public static ReachableToken? Nearest(SyntaxNode node, RuleContext context) => Near(node, context) switch
    {
        [] => null,
        [var first, var second, ..] when first.Nearness >= TokenNearness.Carrier && first.Nearness == second.Nearness => null,
        [var first, ..] => first,
    };

    private static ReachableToken[] Near(SyntaxNode node, RuleContext context) =>
    [
        .. TokenScope.Visible(node, context)
            .Select(TokenHolder.Read)
            .OfType<ReachableToken>()
            .Where(found => !IsCancelled(found.Expression, node))
            .OrderBy(static found => found.Nearness)
            .ThenByDescending(static found => found.Position),
    ];

    private static bool IsCancelled(string expression, SyntaxNode node) => node.FirstAncestorOrSelf<MemberDeclarationSyntax>()?
        .DescendantNodes()
        .OfType<MemberAccessExpressionSyntax>()
        .Where(static access => access.Name.Identifier.ValueText is "Cancel" or "CancelAsync")
        .Any(access => string.Equals(access.Expression.ToString() + ".Token", expression, StringComparison.Ordinal)) is true;
}
