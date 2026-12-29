using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LostPrecision
{
    private const string Double = "double";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.IgnoredOrWrongValue, [SyntaxKind.DivideExpression], Division),
        .. RoundedConstants.Rules,
    ];

    private static ImmutableArray<RuleHit> Division(SyntaxNode node, RuleContext context)
    {
        if (node is not BinaryExpressionSyntax division || IsGridMath(division))
            return [];

        var target = context.Model is null ? Double : TargetOf(division, context);

        if (target is null)
            return [];

        return
        [
            new(
                RuleGuards.Shown(division) + " drops its fraction before it becomes a " + target,
                "(" + target + ")" + ValueShapes.Grouped(division.Left) + " / " + RuleGuards.Shown(division.Right))
            {
                Advisory = ValueShapes.Outermost(division).Parent is CastExpressionSyntax,
            },
        ];
    }

    private static string? TargetOf(BinaryExpressionSyntax division, RuleContext context)
    {
        if (!ValueKinds.IsInteger(context.TypeOf(division)) || IsExact(division, context) || RuleGuards.IsInQuery(division, context))
            return null;

        var outer = ValueShapes.Outermost(division);

        return KeywordOf(outer.Parent is CastExpressionSyntax cast ? context.TypeOf(cast) : context.ConvertedTypeOf(outer));
    }

    private static string? KeywordOf(ITypeSymbol? type) => ValueKinds.Unwrapped(type)?.SpecialType switch
    {
        SpecialType.System_Double => Double,
        SpecialType.System_Single => "float",
        SpecialType.System_Decimal => "decimal",
        _ => null,
    };

    private static bool IsGridMath(BinaryExpressionSyntax division) => (division.FirstAncestorOrSelf<TypeDeclarationSyntax>() ?? ValueShapes.MemberOf(division))
        .DescendantNodes()
        .OfType<BinaryExpressionSyntax>()
        .Any(other => other.IsKind(SyntaxKind.ModuloExpression) && ValueShapes.Same(other.Right, division.Right));

    private static bool IsExact(BinaryExpressionSyntax division, RuleContext context) =>
        Whole(context.ConstantOf(division.Left)) is { } dividend
        && Whole(context.ConstantOf(division.Right)) is { } divisor and not 0m
        && dividend % divisor is 0m;

    private static decimal? Whole(Optional<object?> constant) =>
        constant is { HasValue: true, Value: IConvertible number and not (char or string or bool) } ? number.ToDecimal(CultureInfo.InvariantCulture) : null;
}
