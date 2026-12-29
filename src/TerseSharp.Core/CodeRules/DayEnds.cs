using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DayEnds
{
    private const int TimeParts = 3;

    private static readonly FrozenSet<string> Times = FrozenSet.Create(StringComparer.Ordinal, nameof(DateTime), nameof(DateTimeOffset), nameof(TimeOnly), nameof(TimeSpan));

    public static ImmutableArray<RuleHit> JudgeCreation(SyntaxNode node, RuleContext context)
    {
        if (node is not BaseObjectCreationExpressionSyntax creation || !DateCreations.MayCreate(creation, Times) || !IsLastSecond(creation, context))
            return [];

        return context.Model is null || IsTime(context.TypeOf(creation))
            ? DateHits.Outside(node, context, Hit(creation, "compare with < and the start of the next day, as in value < day.AddDays(1)"))
            : [];
    }

    public static ImmutableArray<RuleHit> JudgeCall(SyntaxNode node, RuleContext context) =>
        node is InvocationExpressionSyntax call && NextDayBefore(call) is { } next && DateReads.OnDate(call, context)
            ? DateHits.Outside(node, context, Hit(call, "compare with < " + RuleGuards.Shown(next)))
            : [];

    public static bool IsLastSecond(BaseObjectCreationExpressionSyntax creation, RuleContext context)
    {
        ImmutableArray<double?> values = [.. DateCreations.ArgumentsOf(creation).Select(argument => DateNumbers.ValueOf(argument.Expression, context))];

        return Enumerable.Range(0, Math.Max(0, values.Length - TimeParts + 1)).Any(at => values.AsSpan(at, TimeParts) is [23, 59, 59]);
    }

    private static bool IsTime(ITypeSymbol? type) => type is INamedTypeSymbol { ContainingNamespace.Name: "System" } named && Times.Contains(named.Name);

    private static RuleHit Hit(ExpressionSyntax end, string fix) =>
        new($"ends the day at {RuleGuards.Shown(end)}, which leaves out its last moments", fix) { Advisory = true };

    private static InvocationExpressionSyntax? NextDayBefore(InvocationExpressionSyntax call) =>
        StepsBack(call) && call.Expression is MemberAccessExpressionSyntax { Expression: InvocationExpressionSyntax next } && IsShift(next, nameof(DateTime.AddDays), "1")
            ? next
            : null;

    private static bool StepsBack(InvocationExpressionSyntax call) =>
        IsShift(call, nameof(DateTime.AddSeconds), "-1") || IsShift(call, nameof(DateTime.AddMilliseconds), "-1");

    private static bool IsShift(InvocationExpressionSyntax call, string method, string amount) =>
        string.Equals(StringCalls.NameOf(call), method, StringComparison.Ordinal)
        && call.ArgumentList.Arguments is [var only]
        && string.Equals(only.ToString(), amount, StringComparison.Ordinal);
}
