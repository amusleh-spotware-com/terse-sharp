using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class StringOperands
{
    public static bool AreCompared(ExpressionSyntax left, ExpressionSyntax right, RuleContext context) =>
        AreText(left, right, context) && !HaveAKnownAnswer(left, right, context) && !RuleGuards.IsInQuery(left, context);

    public static bool IsVacant(ExpressionSyntax expression, RuleContext context) =>
        context.ConstantOf(expression) is { HasValue: true, Value: null or "" }
        || context.SymbolOf(expression) is IFieldSymbol { Name: nameof(string.Empty), ContainingType.SpecialType: SpecialType.System_String };

    private static bool AreText(ExpressionSyntax left, ExpressionSyntax right, RuleContext context) =>
        context.TypeOf(left) is { SpecialType: SpecialType.System_String }
        && context.TypeOf(right) is { SpecialType: SpecialType.System_String };

    private static bool HaveAKnownAnswer(ExpressionSyntax left, ExpressionSyntax right, RuleContext context) =>
        IsVacant(left, context) || IsVacant(right, context) || AreConstant(left, right, context);

    private static bool AreConstant(ExpressionSyntax left, ExpressionSyntax right, RuleContext context) =>
        context.ConstantOf(left).HasValue && context.ConstantOf(right).HasValue;
}
