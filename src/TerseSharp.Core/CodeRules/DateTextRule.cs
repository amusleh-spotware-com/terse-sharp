using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core.CodeRules;

internal static class DateTextRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.DateText, [SyntaxKind.InvocationExpression], DateFormats.JudgeCall),
        new(PolicyRule.DateText, [SyntaxKind.Interpolation], DateFormats.JudgeHole),
        new(PolicyRule.DateText, [SyntaxKind.InvocationExpression], DateFormats.JudgeExact),
        new(PolicyRule.DateText, [SyntaxKind.InvocationExpression], DateParses.Judge),
        new(PolicyRule.DateText, [SyntaxKind.InvocationExpression], WeekNumbers.Judge),
        new(PolicyRule.DateText, [SyntaxKind.SimpleMemberAccessExpression], UnixTimes.JudgeSpan),
        new(PolicyRule.DateText, [SyntaxKind.InvocationExpression], UnixTimes.JudgeCall),
    ];
}
