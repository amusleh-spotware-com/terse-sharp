using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class RegexLoops
{
    private const string Engine = "System.Text.RegularExpressions.Regex";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ModernApi, [SyntaxKind.ForEachStatement], Matched),
        new(PolicyRule.ModernApi, [SyntaxKind.ForEachStatement], Split),
    ];

    private static ImmutableArray<RuleHit> Matched(SyntaxNode node, RuleContext context)
    {
        if (node is not ForEachStatementSyntax { Expression: InvocationExpressionSyntax { ArgumentList.Arguments: [var input, ..] } call } loop || CallSyntax.NameOf(call.Expression) is not "Matches")
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        if (!CanStream(loop, "EnumerateMatches", context) || !LoopVariableUses.Within(loop).All(use => IsPlace(use, context)))
            return [];

        return [new(RuleGuards.Shown(call) + " allocates a Match per hit", Loop(loop.Identifier.ValueText, call, "EnumerateMatches") + Sliced(loop, input))];
    }

    private static ImmutableArray<RuleHit> Split(SyntaxNode node, RuleContext context)
    {
        if (node is not ForEachStatementSyntax { Expression: InvocationExpressionSyntax { ArgumentList.Arguments: [var input, var pattern, ..] } call } loop || CallSyntax.NameOf(call.Expression) is not "Split")
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        if (!HasNoGroup(call, pattern, context) || !CanStream(loop, "EnumerateSplits", context) || !LoopVariableUses.Within(loop).All(use => SpanUses.IsLookedAt(use, context)))
            return [];

        return [new(RuleGuards.Shown(call) + " allocates a string per part", Loop("range", call, "EnumerateSplits") + ", with " + Named(input) + ".AsSpan()[range] for " + loop.Identifier.ValueText)];
    }

    private static bool HasNoGroup(InvocationExpressionSyntax call, ArgumentSyntax pattern, RuleContext context) =>
        context.SymbolOf(call) is IMethodSymbol { IsStatic: true }
        && context.ConstantOf(pattern.Expression) is { HasValue: true, Value: string text }
        && !text.Contains('(', StringComparison.Ordinal);

    private static bool CanStream(ForEachStatementSyntax loop, string form, RuleContext context) =>
        RuleGuards.IsNamed(context.SymbolOf(loop.Expression)?.ContainingType, Engine)
        && context.Resolves(Engine, form)
        && LoopVariableUses.AllowRefStruct(loop, context);

    private static bool IsPlace(IdentifierNameSyntax use, RuleContext context)
    {
        if (use.Parent is not MemberAccessExpressionSyntax access || access.Expression != use)
            return false;

        return access.Name.Identifier.ValueText is "Index" or "Length" || (IsValue(access) && SpanUses.IsLookedAt(access, context));
    }

    private static bool IsValue(MemberAccessExpressionSyntax access) => access.Name.Identifier.ValueText is "Value";

    private static string Loop(string name, InvocationExpressionSyntax call, string form)
    {
        var regex = CallSyntax.ReceiverOf(call.Expression) is { } receiver ? RuleGuards.Shown(receiver) + "." : "";

        return "foreach (var " + name + " in " + regex + form + RuleGuards.Shown(call.ArgumentList) + ")";
    }

    private static string Sliced(ForEachStatementSyntax loop, ArgumentSyntax input)
    {
        var match = loop.Identifier.ValueText;

        return LoopVariableUses.Within(loop).Any(static use => use.Parent is MemberAccessExpressionSyntax access && IsValue(access))
            ? ", with " + Named(input) + ".AsSpan(" + match + ".Index, " + match + ".Length) for " + match + ".Value"
            : "";
    }

    private static string Named(ArgumentSyntax input) =>
        RuleGuards.IsRepeatable(input.Expression) ? ValueShapes.Grouped(input.Expression) : "the input";
}
