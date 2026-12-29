using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ClockDurations
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not BinaryExpressionSyntax { Right: IdentifierNameSyntax start } difference || DateReads.Property(difference.Left, nameof(DateTime.Now), context) is not { } end)
            return [];

        return context.Model is null ? DateHits.Candidate : DateHits.Outside(node, context, Hit(end, start, context));
    }

    private static RuleHit? Hit(ExpressionSyntax end, IdentifierNameSyntax start, RuleContext context) =>
        DateReads.IsDateTime(context.TypeOf(end)) && DateReads.Property(DateReads.Origin(start, context), nameof(DateTime.Now), context) is not null
            ? new($"measures elapsed time as {RuleGuards.Shown(end)} - {start}, an hour off when the clocks change", Timed(start, context))
            : null;

    private static string Timed(IdentifierNameSyntax start, RuleContext context) =>
        context.Resolves("System.Diagnostics.Stopwatch", "GetElapsedTime")
            ? $"Stopwatch.GetElapsedTime({start}), with {start} = Stopwatch.GetTimestamp()"
            : $"{start}.Elapsed, with {start} = Stopwatch.StartNew()";
}
