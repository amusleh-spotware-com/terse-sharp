using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class HiddenCases
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ClosedByDefault, [SyntaxKind.SwitchExpression], Expression),
        new(PolicyRule.ClosedByDefault, [SyntaxKind.SwitchStatement], Statement),
    ];

    private static ImmutableArray<RuleHit> Expression(SyntaxNode node, RuleContext context)
    {
        if (node is not SwitchExpressionSyntax choice || choice.Arms.FirstOrDefault(static arm => arm is { Pattern: DiscardPatternSyntax, WhenClause: null }) is not { } rest)
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        return Closed(choice.GoverningExpression, context) is { } type
            ? [new("_ hides the next case of " + type.Name, ArmFix(SwitchCases.Left(choice, type, context))) { At = rest }]
            : [];
    }

    private static ImmutableArray<RuleHit> Statement(SyntaxNode node, RuleContext context)
    {
        if (node is not SwitchStatementSyntax choice || choice.Sections.SelectMany(static section => section.Labels).OfType<DefaultSwitchLabelSyntax>().FirstOrDefault() is not { } rest)
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        return Closed(choice.Expression, context) is { } type
            ? [new("default hides the next case of " + type.Name, LabelFix(SwitchCases.Left(choice, type, context))) { At = rest, Advisory = true }]
            : [];
    }

    private static INamedTypeSymbol? Closed(ExpressionSyntax subject, RuleContext context) =>
        context.TypeOf(subject) is INamedTypeSymbol type && (type.IsClosed || type.IsUnion) ? type : null;

    private static string ArmFix(string[] left) => left.Length is 0
        ? "drop it, so the compiler reports the next case"
        : "name what it stands for, " + string.Join(", ", left) + ", so the compiler reports the next case";

    private static string LabelFix(string[] left) =>
        (left.Length is 0 ? "name every case" : "name what it stands for, " + string.Join(", ", left))
        + "; only a switch expression without a catch-all reports a missing case";
}
