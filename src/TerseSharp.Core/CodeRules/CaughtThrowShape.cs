using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CaughtThrowShape
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ExceptionFlow, [SyntaxKind.ThrowStatement, SyntaxKind.ThrowExpression], Caught),
    ];

    private static ImmutableArray<RuleHit> Caught(SyntaxNode node, RuleContext context)
    {
        if (ExceptionSyntax.Created(node) is not { } created || !ExceptionSyntax.Guarding(node).Any())
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return context.TypeOf(created) is { } thrown && IsHandledHere(node, thrown, context)
            ? [new("throws " + thrown.Name + " and catches it in the same method", "do here what the catch block does, with a return or a branch")]
            : [];
    }

    private static bool IsHandledHere(SyntaxNode node, ITypeSymbol thrown, RuleContext context) =>
        Handler(node, thrown, context) is { Filter: null } clause
        && !ExceptionSyntax.CatchesAll(clause, context)
        && !NeedsException(clause);

    private static bool NeedsException(CatchClauseSyntax clause) =>
        ExceptionSyntax.Throws(clause) || CaughtValue.IsUsedWhole(clause);

    private static CatchClauseSyntax? Handler(SyntaxNode node, ITypeSymbol thrown, RuleContext context) => ExceptionSyntax.Guarding(node)
        .SelectMany(static guard => guard.Catches)
        .FirstOrDefault(clause => clause.Declaration is not { } declared || (context.TypeOf(declared.Type) is { } caught && ExceptionSyntax.IsKindOf(thrown, caught)));
}
