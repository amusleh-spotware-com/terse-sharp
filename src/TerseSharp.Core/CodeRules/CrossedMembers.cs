using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal readonly record struct MemberPair(ExpressionSyntax Own, MemberAccessExpressionSyntax Others)
{
    public string OwnName => ValueShapes.NameOf(Own);

    public string OtherName => ValueShapes.NameOf(Others);

    public bool IsCrossed => !string.Equals(OwnName.TrimStart('_'), OtherName.TrimStart('_'), StringComparison.OrdinalIgnoreCase);

    public static MemberPair? Parse(BinaryExpressionSyntax test)
    {
        if (!test.IsKind(SyntaxKind.EqualsExpression))
            return null;

        var left = ValueShapes.Bare(test.Left);
        var right = ValueShapes.Bare(test.Right);

        return Between(left, right) ?? Between(right, left);
    }

    public bool Mirrors(MemberPair other) =>
        string.Equals(OwnName, other.OtherName, StringComparison.Ordinal) && string.Equals(OtherName, other.OwnName, StringComparison.Ordinal);

    private static MemberPair? Between(ExpressionSyntax own, ExpressionSyntax others) =>
        own is IdentifierNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } && others is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax } access
            ? new MemberPair(own, access)
            : null;
}

internal static class CrossedMembers
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SuspiciousCode, [SyntaxKind.EqualsExpression], Crossed),
    ];

    private static ImmutableArray<RuleHit> Crossed(SyntaxNode node, RuleContext context)
    {
        if (ValueShapes.MemberOf(node) is not MethodDeclarationSyntax { Identifier.ValueText: "Equals" } method)
            return [];

        if (node is not BinaryExpressionSyntax test || MemberPair.Parse(test) is not { IsCrossed: true } pair || IsMirrored(method, pair))
            return [];

        if (context.Model is not null && !AreSiblings(pair, context))
            return [];

        var own = RuleGuards.Shown(pair.Own);

        return [new("Equals compares " + own + " with " + RuleGuards.Shown(pair.Others), "compare " + own + " with " + RuleGuards.Shown(pair.Others.Expression) + "." + pair.OwnName)];
    }

    private static bool IsMirrored(MethodDeclarationSyntax method, MemberPair pair) => method
        .DescendantNodes()
        .OfType<BinaryExpressionSyntax>()
        .Any(test => MemberPair.Parse(test) is { } other && other.Mirrors(pair));

    private static bool AreSiblings(MemberPair pair, RuleContext context) =>
        context.SymbolOf(pair.Others.Expression) is ILocalSymbol or IParameterSymbol
        && context.SymbolOf(pair.Own) is { IsStatic: false, Kind: SymbolKind.Field or SymbolKind.Property } own
        && IsSibling(own, context.SymbolOf(pair.Others));

    private static bool IsSibling(ISymbol own, ISymbol? other) =>
        own.Kind == other?.Kind && SymbolEqualityComparer.Default.Equals(own.ContainingType, other.ContainingType);
}
