using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class DateHits
{
    public static ImmutableArray<RuleHit> Candidate { get; } = [new("may read a date", "")];

    public static ImmutableArray<RuleHit> Outside(SyntaxNode node, RuleContext context, RuleHit? hit) =>
        hit is null || RuleGuards.IsInQuery(node, context) ? [] : [hit];
}
