using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class RepeatedAxes
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SuspiciousCode, [SyntaxKind.SimpleAssignmentExpression], Repeated) { Syntactic = true },
    ];

    private static ImmutableArray<RuleHit> Repeated(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax second || Before(second) is not { } first || !ValueShapes.Same(first.Right, second.Right))
            return [];

        if (!AreAxes(first.Left, second.Left) || !ReadsAxis(second.Right))
            return [];

        var measured = RuleGuards.Shown(first.Left) + " and " + RuleGuards.Shown(second.Left) + " both get " + RuleGuards.Shown(second.Right);

        return [new(measured, Fix(first, second)) { Advisory = true }];
    }

    private static AssignmentExpressionSyntax? Before(AssignmentExpressionSyntax second) => second.Parent switch
    {
        ExpressionStatementSyntax statement => (ValueShapes.Previous(statement) as ExpressionStatementSyntax)?.Expression as AssignmentExpressionSyntax,
        InitializerExpressionSyntax initializer when initializer.Expressions.IndexOf(second) is > 0 and var at => initializer.Expressions[at - 1] as AssignmentExpressionSyntax,
        _ => null,
    };

    private static bool AreAxes(ExpressionSyntax first, ExpressionSyntax second) =>
        IsAxis(ValueShapes.NameOf(first)) && IsAxis(ValueShapes.NameOf(second)) && string.Equals(Opposite(first.ToString()), second.ToString(), StringComparison.Ordinal);

    private static bool ReadsAxis(ExpressionSyntax value) =>
        value.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(static name => IsAxis(name.Identifier.ValueText));

    private static bool IsAxis(string name) => name
        is "x" or "y" or "X" or "Y" or "dx" or "dy"
        or [.., (>= 'a' and <= 'z') or '_', 'X' or 'Y'];

    private static string Opposite(string name) => name[..^1] + name[^1] switch
    {
        'x' => 'y',
        'y' => 'x',
        'X' => 'Y',
        _ => 'X',
    };

    private static string Fix(AssignmentExpressionSyntax first, AssignmentExpressionSyntax second)
    {
        if (!IsAxis(ValueShapes.NameOf(second.Right)))
            return "use the value of the other axis in one of them";

        var value = second.Right.ToString();
        var wrong = char.ToUpperInvariant(first.Left.ToString()[^1]) == char.ToUpperInvariant(value[^1]) ? second.Left : first.Left;

        return RuleGuards.Shown(wrong) + " = " + Opposite(value);
    }
}
