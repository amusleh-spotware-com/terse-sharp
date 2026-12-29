using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ChainedSteps
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax last || IsFollowed(last) || Chain(last) is not [_, _, ..] steps)
            return [];

        return context.Model is null ? DateHits.Candidate : DateHits.Outside(node, context, Hit(steps, context));
    }

    private static bool IsFollowed(InvocationExpressionSyntax call) =>
        call.Parent is MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax next } && MonthSteps.IsStep(next);

    private static ImmutableArray<InvocationExpressionSyntax> Chain(InvocationExpressionSyntax last)
    {
        var steps = ImmutableArray.CreateBuilder<InvocationExpressionSyntax>();

        for (var step = StepAt(last); step is not null; step = StepAt((step.Expression as MemberAccessExpressionSyntax)?.Expression))
            steps.Insert(0, step);

        return steps.ToImmutable();
    }

    private static InvocationExpressionSyntax? StepAt(ExpressionSyntax? expression) =>
        expression is InvocationExpressionSyntax call && MonthSteps.IsStep(call) ? call : null;

    private static RuleHit? Hit(ImmutableArray<InvocationExpressionSyntax> steps, RuleContext context)
    {
        if (steps[0].Expression is not MemberAccessExpressionSyntax first || !DateReads.OnDate(steps[0], context) || MonthSteps.KeepsItsDay(first.Expression, context))
            return null;

        var start = RuleGuards.Shown(first.Expression);

        return new(string.Create(CultureInfo.InvariantCulture, $"adds months or years in {steps.Length} steps from {start}, and each step can cut the day"), start + "." + Total(steps));
    }

    private static string Total(ImmutableArray<InvocationExpressionSyntax> steps) => steps.All(CountsYears)
        ? $"{MonthSteps.Years}({string.Join(" + ", steps.Select(Amount))})"
        : $"{MonthSteps.Months}({string.Join(" + ", steps.Select(AmountInMonths))})";

    private static bool CountsYears(InvocationExpressionSyntax step) => StringCalls.NameOf(step) is MonthSteps.Years;

    private static string Amount(InvocationExpressionSyntax step) => DateNumbers.Term(step.ArgumentList.Arguments[0].Expression);

    private static string AmountInMonths(InvocationExpressionSyntax step) => CountsYears(step) ? "12 * " + Amount(step) : Amount(step);
}
