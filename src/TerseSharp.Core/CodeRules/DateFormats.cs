using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DateFormats
{
    public static ImmutableArray<RuleHit> JudgeCall(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [var format, ..] } call || StringCalls.NameOf(call) is not nameof(ToString) || !MayBeText(format.Expression))
            return [];

        return context.Model is null ? DateHits.Candidate : Judged(node, context, DateFormatSites.InCall(call, context));
    }

    public static ImmutableArray<RuleHit> JudgeHole(SyntaxNode node, RuleContext context)
    {
        if (node is not InterpolationSyntax { FormatClause: not null } hole)
            return [];

        return context.Model is null ? DateHits.Candidate : Judged(node, context, DateFormatSites.InHole(hole, context));
    }

    public static ImmutableArray<RuleHit> JudgeExact(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [_, var format, ..] } call || StringCalls.NameOf(call) is not ("ParseExact" or "TryParseExact"))
            return [];

        if (context.Model is null)
            return DateHits.Candidate;

        return context.SymbolOf(call)?.ContainingType is { } owner && DateFormatSites.IsDateOrTime(owner) && DateFormatSites.CustomFormat(format, context) is { } text
            ? DateHits.Outside(node, context, DateFormatFaults.Find(text, owner))
            : [];
    }

    private static bool MayBeText(ExpressionSyntax format) => format switch
    {
        LiteralExpressionSyntax { Token.Value: string { Length: > 1 } } => true,
        IdentifierNameSyntax => true,
        MemberAccessExpressionSyntax access => !access.Name.Identifier.ValueText.EndsWith("Culture", StringComparison.Ordinal),
        _ => false,
    };

    private static ImmutableArray<RuleHit> Judged(SyntaxNode node, RuleContext context, DateFormatSite? site) =>
        site is null || RuleGuards.IsInQuery(node, context) ? [] : DateFormatHits.Find(site, context);
}
