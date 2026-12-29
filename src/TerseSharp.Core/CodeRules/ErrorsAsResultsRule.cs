using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class ErrorsAsResultsRule
{
    public const string ResultTypes = "resultTypes";

    public const string BoundaryPaths = "boundaryPaths";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. ThrownOutcomeShape.Rules,
        .. BoundaryCatchShape.Rules,
        .. ResultUseShape.Rules,
    ];

    public static ImmutableArray<RuleHit> Candidates(RuleContext context) =>
        context.Settings(PolicyRule.ErrorsAsResults, ResultTypes).IsEmpty ? [] : ExceptionSyntax.Candidate;

    public static bool IsResult(ITypeSymbol? type, RuleContext context) =>
        type is INamedTypeSymbol named && context.Settings(PolicyRule.ErrorsAsResults, ResultTypes).Any(name => IsCalled(named, name));

    private static bool IsCalled(INamedTypeSymbol type, string name)
    {
        var full = RuleGuards.FullName(type).AsSpan();
        var arity = full.IndexOf('`');

        return string.Equals(type.Name, name, StringComparison.Ordinal) || (arity < 0 ? full : full[..arity]).SequenceEqual(name);
    }
}
