using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SplitCall
{
    public const string Unwritten = "(the text that is split)";

    public static string WrittenText(InvocationExpressionSyntax split) => ChainText.IsShort(TextOf(split)) ? TextOf(split).ToString() : Unwritten;

    public static bool IsCandidate(InvocationExpressionSyntax call) => call is
    {
        Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(string.Split) },
        ArgumentList.Arguments.Count: 1,
    };

    public static bool CutsText(InvocationExpressionSyntax split, RuleContext context) =>
        context.SymbolOf(split) is IMethodSymbol { ContainingType.SpecialType: SpecialType.System_String }
        && HasPlainSeparator(split, context)
        && !RuleGuards.IsInQuery(split, context);

    public static bool CutsAtCharacter(InvocationExpressionSyntax split, RuleContext context) =>
        context.TypeOf(split.ArgumentList.Arguments[0].Expression) is { SpecialType: SpecialType.System_Char };

    public static bool HasSpanForm(InvocationExpressionSyntax split, string member, RuleContext context) =>
        CutsAtCharacter(split, context) ? SpanMembers.TakesElement(context, member) : SpanMembers.TakesText(context, member);

    public static ExpressionSyntax TextOf(InvocationExpressionSyntax split) => CallSyntax.ReceiverOf(split.Expression) ?? split;

    public static string SeparatorOf(InvocationExpressionSyntax split) => RuleGuards.Shown(split.ArgumentList.Arguments[0]);

    private static bool HasPlainSeparator(InvocationExpressionSyntax split, RuleContext context) =>
        CutsAtCharacter(split, context) || context.ConstantOf(split.ArgumentList.Arguments[0].Expression) is { HasValue: true, Value: string { Length: > 0 } };
}
