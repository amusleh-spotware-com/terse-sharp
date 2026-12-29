using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class RoundedConstants
{
    private const double Largest = 7.9E+28;

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.IgnoredOrWrongValue, [SyntaxKind.CastExpression], Rounded) { Syntactic = true },
    ];

    private static ImmutableArray<RuleHit> Rounded(SyntaxNode node, RuleContext context)
    {
        if (node is not CastExpressionSyntax { Type: PredefinedTypeSyntax { Keyword.RawKind: (int)SyntaxKind.DecimalKeyword } } cast)
            return [];

        if (ValueShapes.Bare(cast.Expression) is not LiteralExpressionSyntax { Token: var literal } || Kept(literal) is not { } kept)
            return [];

        var digits = Digits(literal);

        if (!decimal.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var written) || written == kept)
            return [];

        return [new(RuleGuards.Shown(cast) + " becomes " + kept.ToString(CultureInfo.InvariantCulture), "write " + digits + "m")];
    }

    private static decimal? Kept(SyntaxToken literal) => literal.Value switch
    {
        double value when Math.Abs(value) < Largest => (decimal)value,
        float value when Math.Abs(value) < Largest => (decimal)value,
        _ => null,
    };

    private static string Digits(SyntaxToken literal) =>
        literal.Text.Replace("_", "", StringComparison.Ordinal).TrimEnd('d', 'D', 'f', 'F');
}
