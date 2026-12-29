using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TickSpans
{
    private const double TicksPerMicrosecond = 10;

    private static readonly FrozenSet<string> Spans = FrozenSet.Create(StringComparer.Ordinal, nameof(TimeSpan));

    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [{ Expression: LiteralExpressionSyntax literal }] } creation || !DateCreations.MayCreate(creation, Spans))
            return [];

        if (DateNumbers.ValueOf(literal, context) is not (> 1 and < 10_000))
            return [];

        return context.Model is null ? DateHits.Candidate : DateHits.Outside(node, context, Hit(creation, literal, context));
    }

    private static RuleHit? Hit(BaseObjectCreationExpressionSyntax creation, LiteralExpressionSyntax literal, RuleContext context) =>
        RuleGuards.IsNamed(context.TypeOf(creation), "System.TimeSpan") && DateNumbers.ValueOf(literal, context) is { } ticks
            ? new(string.Create(CultureInfo.InvariantCulture, $"makes a TimeSpan of {literal} ticks, which is {ticks / TicksPerMicrosecond} microseconds"), $"TimeSpan.FromSeconds({literal}) for seconds, TimeSpan.FromTicks({literal}) for ticks")
            : null;
}
