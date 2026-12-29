using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class PartialSpans
{
    private static readonly FrozenSet<string> Parts = FrozenSet.Create(StringComparer.Ordinal, "Days", "Hours", "Minutes", "Seconds", "Milliseconds");

    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not MemberAccessExpressionSyntax part || Example(part) is not { } example || !IsLonePart(part))
            return [];

        return context.Model is null ? DateHits.Candidate : DateHits.Outside(node, context, Hit(part, example, context));
    }

    private static RuleHit? Hit(MemberAccessExpressionSyntax part, string example, RuleContext context) =>
        RuleGuards.IsNamed(context.TypeOf(part.Expression), "System.TimeSpan")
            ? new($"reads only the {part.Name} part of a difference, which is {example}", $"{RuleGuards.Shown(part.Expression)}.Total{part.Name}")
            : null;

    private static string? Example(MemberAccessExpressionSyntax part) => part.Name.Identifier.ValueText switch
    {
        "Hours" => "1 for 25 hours",
        "Minutes" => "30 for 90 minutes",
        "Seconds" => "30 for 90 seconds",
        "Milliseconds" => "500 for 1500 milliseconds",
        _ => null,
    };

    private static bool IsLonePart(MemberAccessExpressionSyntax part) => IsDifference(part.Expression) && !ReadsOtherParts(part);

    private static bool IsDifference(ExpressionSyntax span) => DateReads.Bare(span) switch
    {
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.SubtractExpression } => true,
        InvocationExpressionSyntax call => StringCalls.NameOf(call) is "Subtract",
        _ => false,
    };

    private static bool ReadsOtherParts(MemberAccessExpressionSyntax part) =>
        DateScope.Names(part).Any(name => Parts.Contains(name) && !string.Equals(name, part.Name.Identifier.ValueText, StringComparison.Ordinal));
}
