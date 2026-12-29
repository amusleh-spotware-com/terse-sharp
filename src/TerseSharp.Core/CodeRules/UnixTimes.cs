using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnixTimes
{
    public static ImmutableArray<RuleHit> JudgeSpan(SyntaxNode node, RuleContext context)
    {
        if (node is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "TotalSeconds" or "TotalMilliseconds" } total || DateReads.Bare(total.Expression) is not BinaryExpressionSyntax { RawKind: (int)SyntaxKind.SubtractExpression } span)
            return [];

        if (context.Model is null)
            return DateHits.Candidate;

        return DateReads.IsDateTime(context.TypeOf(span.Left)) && IsEpoch(span.Right, context)
            ? DateHits.Outside(node, context, Hit(span.Right, $"new DateTimeOffset({RuleGuards.Shown(span.Left)}).ToUnixTime{total.Name.Identifier.ValueText["Total".Length..]}()"))
            : [];
    }

    public static ImmutableArray<RuleHit> JudgeCall(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "AddSeconds" or "AddMilliseconds" } add, ArgumentList.Arguments: [var count] })
            return [];

        if (context.Model is null)
            return DateHits.Candidate;

        return IsWhole(count, context) && IsEpoch(add.Expression, context)
            ? DateHits.Outside(node, context, Hit(add.Expression, $"DateTimeOffset.FromUnixTime{add.Name.Identifier.ValueText["Add".Length..]}({RuleGuards.Shown(count)}).UtcDateTime"))
            : [];
    }

    private static RuleHit Hit(ExpressionSyntax epoch, string fix) => new($"counts Unix time by hand from {RuleGuards.Shown(epoch)}", fix);

    private static bool IsWhole(ArgumentSyntax count, RuleContext context) =>
        context.TypeOf(count.Expression) is { SpecialType: SpecialType.System_Int32 or SpecialType.System_Int64 };

    private static bool IsEpoch(ExpressionSyntax date, RuleContext context) =>
        DateReads.IsDateTime(context.TypeOf(date)) && StartsIn1970(DateReads.Origin(date, context), context) && context.Resolves("System.DateTimeOffset", "ToUnixTimeSeconds");

    private static bool StartsIn1970(ExpressionSyntax date, RuleContext context) =>
        date is BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [var year, var month, var day, ..] }
        && (DateNumbers.ValueOf(year.Expression, context), DateNumbers.ValueOf(month.Expression, context), DateNumbers.ValueOf(day.Expression, context)) is (1970, 1, 1);
}
