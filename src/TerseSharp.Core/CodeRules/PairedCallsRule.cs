using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal readonly record struct PairedUse(string Receiver, string Argument, SyntaxNode Node);

internal static class PairedCallsRule
{
    public const string Pairs = "pairs";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.PairedCalls, [SyntaxKind.InvocationExpression], Called) { Syntactic = true },
        new(PolicyRule.PairedCalls, [SyntaxKind.AddAssignmentExpression], Added),
    ];

    private static ImmutableArray<RuleHit> Called(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || ClosingsOf(call, context) is not [var first, ..] closings || !DroppedCall.IsOne(call))
            return [];

        if (UseOf(call) is not { } opened || IsClosed(opened, Nodes<InvocationExpressionSyntax>(call).Where(candidate => closings.Contains(CallSyntax.NameOf(candidate.Expression), StringComparer.Ordinal)).Select(UseOf)))
            return [];

        var undoing = opened.Receiver + "." + first + "(" + opened.Argument + ")";

        return [new("calls " + RuleGuards.Shown(DroppedCall.Whole(call)) + " and no " + string.Join(" or ", closings) + " in this file undoes it", "write " + undoing + " where this object ends, with the same receiver and argument") { Shape = undoing }];
    }

    private static ImmutableArray<RuleHit> Added(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax { Left: MemberAccessExpressionSyntax or MemberBindingExpressionSyntax, Right: IdentifierNameSyntax or MemberAccessExpressionSyntax } added || !Declared(context).Any(static pair => pair.IsOperator))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        if (context.SymbolOf(added.Left) is not IEventSymbol)
            return [];

        var opened = HandlerOf(added);
        var removed = Nodes<AssignmentExpressionSyntax>(added).Where(static candidate => candidate.IsKind(SyntaxKind.SubtractAssignmentExpression)).Select(static candidate => (PairedUse?)HandlerOf(candidate));

        return IsClosed(opened, removed)
            ? []
            : [new("adds a handler with " + opened.Receiver + " += " + opened.Argument + " and nothing in this file removes it", "write " + opened.Receiver + " -= " + opened.Argument + " where this object ends") { Shape = opened.Receiver + "+=" + opened.Argument }];
    }

    private static IEnumerable<CallPair> Declared(RuleContext context) =>
        context.Settings(PolicyRule.PairedCalls, Pairs).Select(CallPair.Parse).OfType<CallPair>();

    private static string[] ClosingsOf(InvocationExpressionSyntax call, RuleContext context)
    {
        var name = CallSyntax.NameOf(call.Expression);

        return [.. Declared(context).Where(pair => string.Equals(pair.Opening, name, StringComparison.Ordinal)).Select(static pair => pair.Closing)];
    }

    private static PairedUse? UseOf(InvocationExpressionSyntax call) => CallSyntax.ReceiverOf(call.Expression) is { } receiver and not InstanceExpressionSyntax
        ? new(ConventionText.PathOf(receiver), call.ArgumentList.Arguments is [var first, ..] ? ConventionText.PathOf(first.Expression) : "", call)
        : null;

    private static PairedUse HandlerOf(AssignmentExpressionSyntax assignment) =>
        new(ConventionText.PathOf(assignment.Left), ConventionText.PathOf(assignment.Right), assignment);

    private static bool IsClosed(PairedUse opened, IEnumerable<PairedUse?> closings)
    {
        var aliases = PathAliases.Around(opened.Node);
        var receivers = PathAliases.Spellings(opened.Receiver, aliases);
        var arguments = PathAliases.Spellings(opened.Argument, aliases);

        return closings.OfType<PairedUse>().Any(closing => IsSame(closing, receivers, arguments));
    }

    private static bool IsSame(PairedUse closing, HashSet<string> receivers, HashSet<string> arguments)
    {
        var aliases = PathAliases.Around(closing.Node);

        return arguments.Overlaps(PathAliases.Spellings(closing.Argument, aliases))
            && PathAliases.Spellings(closing.Receiver, aliases).Any(held => receivers.Any(opening => ConventionText.IsSameOrOld(held, opening)));
    }

    private static IEnumerable<TNode> Nodes<TNode>(SyntaxNode within)
        where TNode : SyntaxNode => within.SyntaxTree.GetRoot().DescendantNodes().OfType<TNode>();
}
