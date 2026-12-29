using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnguardedAcquire
{
    private const string MonitorEnter = "Enter";

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.LifetimeAndLocks, [SyntaxKind.InvocationExpression], Acquired)];

    private static ImmutableArray<RuleHit> Acquired(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } taken || ReleaseOf(access, taken) is not { } release)
            return [];

        if (!IsUnguarded(taken, release) || (context.Model is not null && !IsGate(access, context)))
            return [];

        return [new(release + " is not in a finally, so an exception keeps the lock taken", Fix(access, taken, release))];
    }

    private static string? ReleaseOf(MemberAccessExpressionSyntax access, InvocationExpressionSyntax taken) =>
        (access.Name.Identifier.ValueText, taken.ArgumentList.Arguments) switch
        {
            (MonitorEnter, [var gate, ..]) => access.Expression + ".Exit(" + gate + ")",
            ("Wait" or "WaitAsync", _) => access.Expression + ".Release()",
            _ => null,
        };

    private static bool IsGate(MemberAccessExpressionSyntax access, RuleContext context) => access.Name.Identifier.ValueText is MonitorEnter
        ? RuleGuards.IsNamed(context.SymbolOf(access)?.ContainingType, "System.Threading.Monitor")
        : RuleGuards.IsNamed(context.TypeOf(access.Expression), "System.Threading.SemaphoreSlim");

    private static bool IsUnguarded(InvocationExpressionSyntax taken, string release)
    {
        var releases = Releases(taken, release);

        return releases is [var first, ..] && !releases.Any(IsOnFailurePath) && !IsNext(taken, first);
    }

    private static ImmutableArray<InvocationExpressionSyntax> Releases(InvocationExpressionSyntax taken, string release) =>
        LifetimeScope.Function(taken) is { } function
            ?
            [
                .. function.DescendantNodes()
                    .OfType<InvocationExpressionSyntax>()
                    .Where(call => call.SpanStart > taken.Span.End && LifetimeScope.Function(call) == function)
                    .Where(call => string.Equals(call.ToString(), release, StringComparison.Ordinal)),
            ]
            : [];

    private static bool IsOnFailurePath(InvocationExpressionSyntax release) =>
        release.Ancestors().Any(static ancestor => ancestor is FinallyClauseSyntax or CatchClauseSyntax);

    private static bool IsNext(InvocationExpressionSyntax taken, InvocationExpressionSyntax release) =>
        taken.FirstAncestorOrSelf<StatementSyntax>() is { Parent: BlockSyntax block } statement
        && block.Statements.SkipWhile(other => other != statement).Skip(1).FirstOrDefault()?.Span.Contains(release.Span) is true;

    private static string Fix(MemberAccessExpressionSyntax access, InvocationExpressionSyntax taken, string release) => taken switch
    {
        { ArgumentList.Arguments: [var gate, ..] } when access.Name.Identifier.ValueText is MonitorEnter => "lock (" + gate + ") { ... }",
        { Parent: AwaitExpressionSyntax awaited } => Guarded(awaited, release),
        _ => Guarded(taken, release),
    };

    private static string Guarded(ExpressionSyntax taken, string release) =>
        RuleGuards.Shown(taken) + "; try { ... } finally { " + release + "; }";
}
