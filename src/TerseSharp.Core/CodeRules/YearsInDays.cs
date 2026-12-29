using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class YearsInDays
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || ProductIn(call) is not { } product)
            return [];

        return context.Model is null ? DateHits.Candidate : DateHits.Outside(node, context, Hit(call, product, context));
    }

    private static BinaryExpressionSyntax? ProductIn(InvocationExpressionSyntax call) =>
        StringCalls.NameOf(call) is "AddDays"
        && call.ArgumentList.Arguments is [{ Expression: BinaryExpressionSyntax { RawKind: (int)SyntaxKind.MultiplyExpression } product }]
            ? product
            : null;

    private static RuleHit? Hit(InvocationExpressionSyntax call, BinaryExpressionSyntax product, RuleContext context) =>
        DateReads.OnDate(call, context) && YearsOf(product, context) is { } years
            ? new($"adds {RuleGuards.Shown(product)} days instead of years", $"{Receiver(call)}.AddYears({years})")
            : null;

    private static string Receiver(InvocationExpressionSyntax call) =>
        call.Expression is MemberAccessExpressionSyntax access ? RuleGuards.Shown(access.Expression) : "";

    private static string? YearsOf(BinaryExpressionSyntax product, RuleContext context) =>
        Counted(product.Left, product.Right, context) ?? Counted(product.Right, product.Left, context);

    private static string? Counted(ExpressionSyntax length, ExpressionSyntax count, RuleContext context) =>
        (DateNumbers.ValueOf(length, context), context.TypeOf(count)?.SpecialType) switch
        {
            (365 or 365.25 or 366, SpecialType.System_Int32) => RuleGuards.Shown(count),
            (-365 or -365.25 or -366, SpecialType.System_Int32) => DateNumbers.Negated(count),
            _ => null,
        };
}
