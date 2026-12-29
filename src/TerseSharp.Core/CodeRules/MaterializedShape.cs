using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class MaterializedShape
{
    private static readonly FrozenSet<string> Terminals = new[]
    {
        nameof(Enumerable.ToList), nameof(Enumerable.ToArray), nameof(Enumerable.ToHashSet), nameof(Enumerable.ToDictionary),
        nameof(Enumerable.Count), nameof(Enumerable.Any), nameof(Enumerable.All), nameof(Enumerable.First), nameof(Enumerable.FirstOrDefault),
        nameof(Enumerable.Single), nameof(Enumerable.SingleOrDefault), nameof(Enumerable.Last), nameof(Enumerable.LastOrDefault),
        nameof(Enumerable.Sum), nameof(Enumerable.Min), nameof(Enumerable.Max), nameof(Enumerable.Average),
    }.ToFrozenSet(StringComparer.Ordinal);

    public static CodeRule Rule { get; } = new(PolicyRule.LinqWaste, [SyntaxKind.SimpleMemberAccessExpression], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not MemberAccessExpressionSyntax access || LinqCalls.SourceOf(access.Expression) is not { } source || CopyUses.NeedOf(access) is not { } need)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return LinqCalls.IsPlainCopy(access.Expression, source, context) && IsMet(need, access, source, context)
            ? [new("copies " + RuleGuards.Shown(source) + " only to use " + access.Name.Identifier.ValueText + " of the copy", CopyUses.FixOf(access, source, context))]
            : [];
    }

    private static bool IsMet(CopyNeed need, MemberAccessExpressionSyntax access, ExpressionSyntax source, RuleContext context) => need switch
    {
        CopyNeed.Nothing => true,
        CopyNeed.QuietSource => QuietCode.IsQuiet(source, context),
        CopyNeed.SettledCall => CopyUses.CallOf(access) is { } call && SourceRoot.IsSettled(source, call.ArgumentList, context),
        _ => EndOf(CopyUses.CallOf(access)) is { } end && SourceRoot.IsSettled(source, end, context),
    };

    private static InvocationExpressionSyntax? EndOf(InvocationExpressionSyntax? call)
    {
        var end = call;

        while (end?.Parent is MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax next })
            end = next;

        return end is not null && Terminals.Contains(CallSyntax.NameOf(end.Expression)) ? end : null;
    }
}
