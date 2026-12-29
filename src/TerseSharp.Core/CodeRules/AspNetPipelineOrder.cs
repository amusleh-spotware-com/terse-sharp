using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetPipelineOrder
{
    private const string Authentication = "UseAuthentication";

    private const string Authorization = "UseAuthorization";

    private const string RateLimiter = "UseRateLimiter";

    private const string UnknownUser = "the token is checked before the user is known";

    private static readonly FrozenDictionary<string, ImmutableArray<AspNetPipelineNeed>> Needs = new Dictionary<string, ImmutableArray<AspNetPipelineNeed>>(StringComparer.Ordinal)
    {
        [Authorization] = [new(Authentication, "every request is still anonymous there"), new("UseCors", "a refused request gets no CORS header")],
        ["UseAntiforgery"] = [new(Authentication, UnknownUser), new(Authorization, UnknownUser)],
        [RateLimiter] = [new("UseRouting", "the limits of single endpoints are ignored")],
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.AspNetCore, [SyntaxKind.InvocationExpression], Early)];

    private static ImmutableArray<RuleHit> Early(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || !Needs.TryGetValue(CallSyntax.NameOf(call.Expression), out var needs))
            return [];

        ImmutableArray<AspNetPipelineNeed> late = [.. needs.Where(need => IsLate(need.Step, call))];

        if (late.IsEmpty)
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return AspNetTypes.IsDeclaredIn(context.SymbolOf(call), AspNetTypes.Builders) && HasSubject(call) ? [.. late.Select(need => Moved(need, call))] : [];
    }

    private static RuleHit Moved(AspNetPipelineNeed need, InvocationExpressionSyntax call)
    {
        var name = CallSyntax.NameOf(call.Expression);

        return new(name + " runs before " + need.Step + ", so " + need.Harm, "move " + name + " below " + need.Step);
    }

    private static bool IsLate(string step, InvocationExpressionSyntax call) =>
        Following(call).Any(other => IsStep(other, step)) && !AspNetChains.Calls(AspNetChains.ScopeOf(call), step).Any(other => IsBefore(other, call));

    private static bool IsStep(InvocationExpressionSyntax call, string step) =>
        string.Equals(CallSyntax.NameOf(call.Expression), step, StringComparison.Ordinal);

    private static IEnumerable<InvocationExpressionSyntax> Following(InvocationExpressionSyntax call) => call.FirstAncestorOrSelf<StatementSyntax>() is ExpressionStatementSyntax statement
        ? AspNetChains.StatementsBeside(statement)
            .OfType<ExpressionStatementSyntax>()
            .SelectMany(static other => AspNetChains.Links(other.Expression))
            .Where(other => IsBefore(call, other) && AspNetChains.SharesRoot(call, other))
        : [];

    private static bool IsBefore(InvocationExpressionSyntax first, InvocationExpressionSyntax second) =>
        first.ArgumentList.SpanStart < second.ArgumentList.SpanStart;

    private static bool HasSubject(InvocationExpressionSyntax call) => !IsStep(call, RateLimiter) || call.SyntaxTree
        .GetRoot()
        .DescendantNodes()
        .OfType<SimpleNameSyntax>()
        .Any(static name => name.Identifier.ValueText is "RequireRateLimiting" or "EnableRateLimiting" or "EnableRateLimitingAttribute");
}
