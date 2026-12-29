using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed record TestedValue(ExpressionSyntax Operand, string Pattern)
{
    private static readonly FrozenDictionary<SyntaxKind, (string Straight, string Mirrored)> Signs = new Dictionary<SyntaxKind, (string, string)>
    {
        [SyntaxKind.EqualsExpression] = ("", ""),
        [SyntaxKind.LessThanExpression] = ("< ", "> "),
        [SyntaxKind.LessThanOrEqualExpression] = ("<= ", ">= "),
        [SyntaxKind.GreaterThanExpression] = ("> ", "< "),
        [SyntaxKind.GreaterThanOrEqualExpression] = (">= ", "<= "),
    }.ToFrozenDictionary();

    public bool IsNewer { get; init; }

    public bool IsBound => Pattern is ['<' or '>', ..];

    public static TestedValue? From(ExpressionSyntax condition, RuleContext context) => OperandSyntax.Stripped(condition) switch
    {
        IsPatternExpressionSyntax match => Matched(match),
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.IsExpression, Right: not NullableTypeSyntax } typed => new(typed.Left, RuleGuards.Shown(typed.Right)) { IsNewer = true },
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalAndExpression } both => Joined(both, " and ", context),
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalOrExpression } either => Joined(either, " or ", context),
        BinaryExpressionSyntax comparison => Compared(comparison, context),
        _ => null,
    };

    public static TestedValue? Compared(BinaryExpressionSyntax comparison, RuleContext context)
    {
        if (!Signs.TryGetValue(comparison.Kind(), out var signs) || PatternConstant.IsCustom(comparison, context))
            return null;

        if (PatternConstant.Fits(comparison.Right, comparison.Left, context))
            return Signed(comparison.Left, signs.Straight, comparison.Right);

        return PatternConstant.Fits(comparison.Left, comparison.Right, context) ? Signed(comparison.Right, signs.Mirrored, comparison.Left) : null;
    }

    private static TestedValue? Signed(ExpressionSyntax operand, string sign, ExpressionSyntax constant) =>
        sign.Length > 0 && constant.IsKind(SyntaxKind.NullLiteralExpression)
            ? null
            : new(operand, sign + RuleGuards.Shown(constant)) { IsNewer = sign.Length > 0 };

    private static TestedValue? Matched(IsPatternExpressionSyntax match) =>
        Names(match) && match.Pattern.DescendantNodesAndSelf().Any(static node => node is BinaryPatternSyntax or UnaryPatternSyntax)
            ? null
            : new(match.Expression, RuleGuards.Shown(match.Pattern));

    private static TestedValue? Joined(BinaryExpressionSyntax pair, string word, RuleContext context)
    {
        if (Names(pair) || From(pair.Left, context) is not { } left || From(pair.Right, context) is not { } right)
            return null;

        return OperandSyntax.AreSame(left.Operand, right.Operand)
            ? new(left.Operand, Grouped(left.Pattern, word) + word + Grouped(right.Pattern, word)) { IsNewer = true }
            : null;
    }

    private static bool Names(ExpressionSyntax test) => test.DescendantNodes().Any(static node => node is SingleVariableDesignationSyntax);

    private static string Grouped(string pattern, string word) =>
        word is " and " && pattern.Contains(" or ", StringComparison.Ordinal) ? "(" + pattern + ")" : pattern;
}
