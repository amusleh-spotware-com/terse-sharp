using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ZoneOffsets
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(TimeZoneInfo.BaseUtcOffset) } offset || DateBeside(Whole(offset)) is not { } date)
            return [];

        return context.Model is null ? DateHits.Candidate : DateHits.Outside(node, context, Hit(offset, date, context));
    }

    private static RuleHit? Hit(MemberAccessExpressionSyntax offset, ExpressionSyntax date, RuleContext context) =>
        RuleGuards.IsNamed(context.SymbolOf(offset)?.ContainingType, "System.TimeZoneInfo") && DateReads.IsDate(context.TypeOf(date))
            ? new($"shifts a date by {RuleGuards.Shown(offset)}, which leaves out daylight saving time", $"{RuleGuards.Shown(offset.Expression)}.GetUtcOffset({DateReads.Named(date, "date")})")
            : null;

    private static SyntaxNode Whole(SyntaxNode offset) => offset.Parent switch
    {
        ParenthesizedExpressionSyntax outer => Whole(outer),
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "TotalHours" or "TotalMinutes" or "TotalSeconds" } outer => Whole(outer),
        _ => offset,
    };

    private static ExpressionSyntax? DateBeside(SyntaxNode offset) => offset.Parent switch
    {
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression or (int)SyntaxKind.SubtractExpression } sum => ReferenceEquals(sum.Left, offset) ? sum.Right : sum.Left,
        ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax call } } when IsShift(call) => call.Expression,
        _ => null,
    };

    private static bool IsShift(MemberAccessExpressionSyntax call) =>
        call.Name.Identifier.ValueText is "Add" or "Subtract" or "AddHours" or "AddMinutes" or "AddSeconds";
}
