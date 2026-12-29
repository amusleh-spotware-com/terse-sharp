using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class FoldFixes
{
    private const string Note = " - the result can differ from the culture's casing";

    public static string Operator(BinaryExpressionSyntax comparison, FoldedPair pair, RuleContext context) =>
        pair.Fold.IsLetter && !StringCalls.HasComparison(context, SpecialType.System_Char, nameof(char.Equals))
            ? Invariant(pair.Left, pair) + " " + comparison.OperatorToken.ValueText + " " + Invariant(pair.Right, pair) + Note
            : Negation(comparison) + (pair.Fold.IsLetter ? OnValue(pair, nameof(char.Equals)) : OnType(pair, nameof(string.Equals))) + Note;

    public static string Call(InvocationExpressionSyntax call, FoldedPair pair, RuleContext context) => StringCalls.NameOf(call) switch
    {
        nameof(string.Equals) => OnType(pair, nameof(string.Equals)) + Note,
        nameof(string.Compare) or nameof(string.CompareTo) => OnType(pair, nameof(string.Compare)) + Note,
        nameof(string.Contains) when !StringCalls.HasComparison(context, SpecialType.System_String, nameof(string.Contains)) =>
            "(" + OnValue(pair, nameof(string.IndexOf)) + " >= 0)" + Note,
        var name => OnValue(pair, name) + Note,
    };

    private static string Negation(BinaryExpressionSyntax comparison) => comparison.IsKind(SyntaxKind.NotEqualsExpression) ? "!" : "";

    private static string OnType(FoldedPair pair, string method) =>
        "string." + method + "(" + RuleGuards.Shown(pair.Left) + ", " + RuleGuards.Shown(pair.Right) + ", StringComparison.OrdinalIgnoreCase)";

    private static string OnValue(FoldedPair pair, string method) =>
        Receiver(pair.Left) + "." + method + "(" + RuleGuards.Shown(pair.Right) + ", StringComparison.OrdinalIgnoreCase)";

    private static string Receiver(ExpressionSyntax value) =>
        value is CastExpressionSyntax or BinaryExpressionSyntax or ConditionalExpressionSyntax or PrefixUnaryExpressionSyntax or AwaitExpressionSyntax
            ? "(" + RuleGuards.Shown(value) + ")"
            : RuleGuards.Shown(value);

    private static string Invariant(ExpressionSyntax value, FoldedPair pair) =>
        value is LiteralExpressionSyntax ? RuleGuards.Shown(value) : "char." + pair.Fold.Name + "Invariant(" + RuleGuards.Shown(value) + ")";
}
