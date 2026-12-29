using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed record IfLadder(string Head, ImmutableArray<BranchArm> Arms, BranchOutcome Last)
{
    public static IfLadder? From(IfStatementSyntax start)
    {
        ImmutableArray<IfStatementSyntax> links = start.Else is null ? [.. Guards(start)] : [.. Chained(start)];

        if (start.Parent is ElseClauseSyntax || links is not [.., var end] || links.Any(static link => link.ContainsDirectives))
            return null;

        return BranchOutcome.From(start.Statement) is { Throws: false } first && Fallback(start, end, first) is { } last
            ? Joined(first.Head, links, last)
            : null;
    }

    public static bool IsGuard(StatementSyntax? statement) =>
        statement is IfStatementSyntax { Else: null } guard && BranchOutcome.From(guard.Statement) is { Returns: true };

    private static IfLadder? Joined(string head, ImmutableArray<IfStatementSyntax> links, BranchOutcome last)
    {
        ImmutableArray<BranchArm> arms = [.. links.Select(link => Arm(link, head)).OfType<BranchArm>()];

        return arms.Length == links.Length ? new(head, arms, last) : null;
    }

    private static BranchArm? Arm(IfStatementSyntax link, string head) =>
        BranchOutcome.From(link.Statement) is { } outcome && string.Equals(outcome.Head, head, StringComparison.Ordinal)
            ? new(link.Condition, outcome.Value)
            : null;

    private static BranchOutcome? Fallback(IfStatementSyntax start, IfStatementSyntax end, BranchOutcome first)
    {
        var last = BranchOutcome.From(end.Else is { } otherwise ? otherwise.Statement : Following(start, end, first));

        return last is { Throws: true } || string.Equals(last?.Head, first.Head, StringComparison.Ordinal) ? last : null;
    }

    private static StatementSyntax? Following(IfStatementSyntax start, IfStatementSyntax end, BranchOutcome first) =>
        first.Returns ? StatementOrder.After(start.Else is null ? end : start) : null;

    private static IEnumerable<IfStatementSyntax> Guards(IfStatementSyntax start) =>
        StatementOrder.From(start).TakeWhile(IsGuard).OfType<IfStatementSyntax>();

    private static IEnumerable<IfStatementSyntax> Chained(IfStatementSyntax start)
    {
        for (var current = start; current is not null; current = current.Else?.Statement as IfStatementSyntax)
            yield return current;
    }
}
