using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class BoundaryCatchShape
{
    private static readonly ConcurrentDictionary<string, FileGlob> Compiled = new(StringComparer.Ordinal);

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ErrorsAsResults, [SyntaxKind.CatchClause], Caught) { Syntactic = true },
    ];

    private static ImmutableArray<RuleHit> Caught(SyntaxNode node, RuleContext context)
    {
        var boundaries = context.Settings(PolicyRule.ErrorsAsResults, ErrorsAsResultsRule.BoundaryPaths);

        if (boundaries.IsEmpty || node is not CatchClauseSyntax clause || IsAlwaysLegal(clause))
            return [];

        return boundaries.Any(glob => Compiled.GetOrAdd(glob, FileGlob.Compile).MatchesRelative(context.Path)) ? Mapped(clause) : [Outside(clause)];
    }

    private static bool IsAlwaysLegal(CatchClauseSyntax clause) =>
        clause.Declaration?.Type.GetLastToken().ValueText is "OperationCanceledException" or "TaskCanceledException"
        || ExceptionSyntax.Within(clause.Block).Any(static node => node is ThrowStatementSyntax { Expression: null });

    private static ImmutableArray<RuleHit> Mapped(CatchClauseSyntax clause) => clause.Block.Statements.Count is > 1 and var count
        ? [new(string.Create(CultureInfo.InvariantCulture, $"a boundary catch of {count} statements"), "map the exception to a failure in one expression, such as return Failure.From(error)") { Advisory = true }]
        : [];

    private static RuleHit Outside(CatchClauseSyntax clause) => new(
        "catches " + (clause.Declaration is { } declared ? RuleGuards.Shown(declared.Type) : "everything") + " outside boundaryPaths",
        "let it reach the boundary, or have the call that fails return a failure value");
}
