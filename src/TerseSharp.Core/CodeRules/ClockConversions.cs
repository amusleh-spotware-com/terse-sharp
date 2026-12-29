using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ClockConversions
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [var date, var target] } call || !IsConversion(call) || !DateClock.MayRead(date.Expression))
            return [];

        return context.Model is null ? DateHits.Candidate : DateHits.Outside(node, context, Hit(call, date.Expression, target.Expression, context));
    }

    private static bool IsConversion(InvocationExpressionSyntax call) =>
        StringCalls.NameOf(call) is nameof(DateTime.SpecifyKind) or nameof(TimeZoneInfo.ConvertTimeFromUtc) or nameof(TimeZoneInfo.ConvertTimeToUtc);

    private static RuleHit? Hit(InvocationExpressionSyntax call, ExpressionSyntax date, ExpressionSyntax target, RuleContext context)
    {
        if (context.SymbolOf(call)?.ContainingType is not { Name: nameof(DateTime) or nameof(TimeZoneInfo) })
            return null;

        var shown = RuleGuards.Shown(date);

        return (StringCalls.NameOf(call), DateClock.KindOf(date, context), TargetOf(target, context)) switch
        {
            (nameof(DateTime.SpecifyKind), ClockKind.Local, ClockKind.Utc) => new($"labels {shown}, a local time, as UTC without converting it", DateClock.Swapped(date)),
            (nameof(DateTime.SpecifyKind), ClockKind.Utc, ClockKind.Local) => new($"labels {shown}, a UTC time, as local without converting it", DateClock.Swapped(date)),
            (nameof(TimeZoneInfo.ConvertTimeFromUtc), ClockKind.Local, _) => new($"converts {shown} from UTC, but it is local time, so the call throws", $"TimeZoneInfo.ConvertTimeFromUtc({DateClock.Swapped(date)}, {RuleGuards.Shown(target)})"),
            (nameof(TimeZoneInfo.ConvertTimeToUtc), ClockKind.Utc, not ClockKind.Utc) => new($"converts {shown} to UTC, but it is UTC already, so the call throws", shown),
            _ => null,
        };
    }

    private static ClockKind TargetOf(ExpressionSyntax target, RuleContext context) => context.SymbolOf(target)?.Name switch
    {
        nameof(DateTimeKind.Utc) => ClockKind.Utc,
        nameof(DateTimeKind.Local) => ClockKind.Local,
        _ => ClockKind.Unknown,
    };
}
