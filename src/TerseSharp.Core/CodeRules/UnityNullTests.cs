using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnityNullTests
{
    private const string Skipped = " skips Unity's destroyed check";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.Unity, [SyntaxKind.IsPatternExpression], Matched),
        new(PolicyRule.Unity, [SyntaxKind.CoalesceExpression], Replaced),
    ];

    private static ImmutableArray<RuleHit> Matched(SyntaxNode node, RuleContext context)
    {
        if (node is not IsPatternExpressionSyntax match || EmptyIn(match.Pattern) is not { } empty)
            return [];

        return context.Model is null || UnityTypes.IsObject(context.TypeOf(match.Expression))
            ? [new(RuleGuards.Shown(match) + Skipped, Compared(match, empty))]
            : [];
    }

    private static RecursivePatternSyntax? EmptyIn(PatternSyntax pattern) => pattern switch
    {
        UnaryPatternSyntax negated => EmptyIn(negated.Pattern),
        RecursivePatternSyntax { Type: null, PositionalPatternClause: null, PropertyPatternClause.Subpatterns.Count: 0 } empty => empty,
        _ => null,
    };

    private static string Compared(IsPatternExpressionSyntax match, RecursivePatternSyntax empty)
    {
        var test = match.Pattern is UnaryPatternSyntax ? " == null" : " != null";

        return empty.Designation is SingleVariableDesignationSyntax { Identifier.ValueText: var name }
            ? "var " + name + " = " + RuleGuards.Shown(match.Expression) + ", then " + name + test
            : ValueShapes.Grouped(match.Expression) + test;
    }

    private static ImmutableArray<RuleHit> Replaced(SyntaxNode node, RuleContext context)
    {
        if (node is not BinaryExpressionSyntax pair)
            return [];

        return context.Model is null || (UnityTypes.IsObject(context.TypeOf(pair.Left)) && !IsReported(context))
            ? [new(RuleGuards.Shown(pair) + Skipped, Chosen(pair))]
            : [];
    }

    private static string Chosen(BinaryExpressionSyntax pair)
    {
        var left = RuleGuards.Shown(pair.Left);

        return RuleGuards.IsRepeatable(pair.Left)
            ? left + " != null ? " + left + " : " + RuleGuards.Shown(pair.Right)
            : "keep " + left + " in a local and choose with != null";
    }

    private static bool IsReported(RuleContext context) =>
        context.Project is { } project && ProjectDiagnostics.Descriptors(project).Any(static descriptor => descriptor.Id is "UNT0007");
}
