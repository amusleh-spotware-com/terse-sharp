using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AssertTautologies
{
    private static readonly FrozenSet<string> Comparisons = FrozenSet.Create(StringComparer.Ordinal, "Equal", "StrictEqual", "Equivalent", "Same", "AreEqual", "AreSame");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.TestStrength, [SyntaxKind.InvocationExpression], Constant),
        new(PolicyRule.TestStrength, [SyntaxKind.InvocationExpression], Itself),
    ];

    private static ImmutableArray<RuleHit> Constant(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: LiteralExpressionSyntax value }, ..] } call || !AlwaysHolds(CallSyntax.NameOf(call.Expression), value))
            return [];

        return context.Model is null || TestLibraries.IsAssertion(context.SymbolOf(call))
            ? [new(OperandSyntax.OneLine(call) + " can never fail", "assert on a value the test computed, or delete the call")]
            : [];
    }

    private static bool AlwaysHolds(string name, LiteralExpressionSyntax value) => name switch
    {
        "True" or "IsTrue" => value.IsKind(SyntaxKind.TrueLiteralExpression),
        "False" or "IsFalse" => value.IsKind(SyntaxKind.FalseLiteralExpression),
        _ => false,
    };

    private static ImmutableArray<RuleHit> Itself(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: var expected }, { Expression: var actual }] } call || !Comparisons.Contains(CallSyntax.NameOf(call.Expression)))
            return [];

        if (expected is not (LiteralExpressionSyntax or IdentifierNameSyntax) || !OperandSyntax.AreSame(expected, actual))
            return [];

        return context.Model is null || (TestLibraries.IsAssertion(context.SymbolOf(call)) && IsSettled(expected, context))
            ? [new(OperandSyntax.OneLine(call) + " compares " + RuleGuards.Shown(expected) + " with itself", "compare the computed value with the expected one")]
            : [];
    }

    private static bool IsSettled(ExpressionSyntax value, RuleContext context) => value is LiteralExpressionSyntax
        || (context.SymbolOf(value) is ILocalSymbol or IParameterSymbol or IFieldSymbol && context.TypeOf(value) is { DeclaringSyntaxReferences.IsEmpty: true });
}
