using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ProcessWaits
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.FrameworkMisuse, [SyntaxKind.InvocationExpression], Early),
    ];

    private static ImmutableArray<RuleHit> Early(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "WaitForExit" or "WaitForExitAsync" } access })
            return [];

        if (IsKilled(access) || ReadLate(access) is not { } late)
            return [];

        if (context.Model is not null && !RuleGuards.IsNamed(context.TypeOf(access.Expression), "System.Diagnostics.Process"))
            return [];

        var stream = RuleGuards.Shown(late);

        return [new(RuleGuards.Shown(access) + " waits before " + stream + " is read, so a full pipe stops both", "read " + stream + " before the wait; with both streams redirected, start ReadToEndAsync on each first")];
    }

    private static bool IsKilled(MemberAccessExpressionSyntax wait) =>
        OnSameProcess(wait).Any(use => use.SpanStart < wait.SpanStart && use.Name.Identifier.ValueText is "Kill");

    private static MemberAccessExpressionSyntax? ReadLate(MemberAccessExpressionSyntax wait)
    {
        if (wait.FirstAncestorOrSelf<StatementSyntax>()?.Parent is not BlockSyntax block)
            return null;

        var reads = OnSameProcess(wait).Where(static use => use.Name.Identifier.ValueText is "StandardOutput" or "StandardError").ToArray();
        var started = reads.Where(read => read.SpanStart < wait.SpanStart).ToArray();

        return reads
            .Where(read => read.SpanStart > wait.Span.End && block.Span.Contains(read.Span))
            .FirstOrDefault(read => !started.Any(other => ValueShapes.Same(other, read)));
    }

    private static IEnumerable<MemberAccessExpressionSyntax> OnSameProcess(MemberAccessExpressionSyntax wait) => ValueShapes.MemberOf(wait)
        .DescendantNodes()
        .OfType<MemberAccessExpressionSyntax>()
        .Where(use => ValueShapes.Same(use.Expression, wait.Expression));
}
