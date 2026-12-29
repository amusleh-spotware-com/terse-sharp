using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class RoundedConstants
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.IgnoredOrWrongValue, [SyntaxKind.CastExpression], Rounded) { Syntactic = true },
    ];

    private static ImmutableArray<RuleHit> Rounded(SyntaxNode node, RuleContext context)
    {
        if (node is not CastExpressionSyntax { Type: PredefinedTypeSyntax { Keyword.RawKind: (int)SyntaxKind.DecimalKeyword } } cast)
            return [];

        if (ValueShapes.Bare(cast.Expression) is not LiteralExpressionSyntax { Token: var literal } || CarrierOf(literal) is not { } carrier)
            return [];

        var written = Written(literal);

        if (SignificantDigits(written) <= carrier.Digits || !decimal.TryParse(written, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            return [];

        var digits = carrier.Digits.ToString(CultureInfo.InvariantCulture);

        return [new(RuleGuards.Shown(cast) + " goes through a " + carrier.Name + ", which is exact to " + digits + " digits only", "write " + written + "m")];
    }

    private static (string Name, int Digits)? CarrierOf(SyntaxToken literal) => literal.Value switch
    {
        double => ("double", 15),
        float => ("float", 7),
        _ => null,
    };

    private static string Written(SyntaxToken literal) =>
        literal.Text.Replace("_", "", StringComparison.Ordinal).TrimEnd('d', 'D', 'f', 'F');

    private static int SignificantDigits(ReadOnlySpan<char> written)
    {
        var exponent = written.IndexOfAny('e', 'E');
        var mantissa = exponent < 0 ? written : written[..exponent];
        var digits = mantissa.Trim("0.");

        return digits.Contains('.') ? digits.Length - 1 : digits.Length;
    }
}
