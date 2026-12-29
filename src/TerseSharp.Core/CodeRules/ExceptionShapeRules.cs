using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ExceptionShapeRules
{
    private const string NameTheFailure = "throw a type that names the failure, such as InvalidOperationException";

    private static readonly ImmutableArray<(string Type, string Fix)> VagueTypes =
    [
        (ExceptionSyntax.Root, NameTheFailure),
        ("System.SystemException", NameTheFailure),
        ("System.NullReferenceException", "throw ArgumentNullException for a missing argument, else InvalidOperationException"),
    ];

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ExceptionShape, [SyntaxKind.CatchClause], EmptyBare) { Syntactic = true },
        new(PolicyRule.ExceptionShape, [SyntaxKind.CatchClause], EmptyTyped),
        new(PolicyRule.ExceptionShape, [SyntaxKind.CatchClause], NullReference),
        new(PolicyRule.ExceptionShape, [SyntaxKind.ExpressionStatement, SyntaxKind.ArrowExpressionClause], Dropped),
        new(PolicyRule.ExceptionShape, [SyntaxKind.ThrowStatement, SyntaxKind.ThrowExpression], Vague),
        .. LostCauseShape.Rules,
        .. CancellationCatchShape.Rules,
        .. CatchAllShape.Rules,
    ];

    private static ImmutableArray<RuleHit> EmptyBare(SyntaxNode node, RuleContext context) =>
        node is CatchClauseSyntax { Declaration: null } clause ? Empty(clause) : [];

    private static ImmutableArray<RuleHit> EmptyTyped(SyntaxNode node, RuleContext context) =>
        node is CatchClauseSyntax { Declaration: not null } clause && ExceptionSyntax.CatchesAll(clause, context) ? Empty(clause) : [];

    private static ImmutableArray<RuleHit> Empty(CatchClauseSyntax clause) =>
        clause.Filter is null && clause.Block.Statements.All(static statement => statement is EmptyStatementSyntax)
            ? [new("an empty " + CatchAllShape.Head(clause) + " hides every failure", "catch the type this try expects, or log the exception and rethrow it")]
            : [];

    private static ImmutableArray<RuleHit> NullReference(SyntaxNode node, RuleContext context) =>
        node is CatchClauseSyntax { Declaration.Type: { } type } && ExceptionSyntax.Names(type, "System.NullReferenceException", context)
            ? [new("catches NullReferenceException", "test the value for null before the call that fails")]
            : [];

    private static ImmutableArray<RuleHit> Dropped(SyntaxNode node, RuleContext context)
    {
        if (DroppedCall.ValueOf(node) is not ObjectCreationExpressionSyntax created)
            return [];

        if (context.Model is not null && !RuleGuards.IsOrDerivesFrom(context.TypeOf(created), ExceptionSyntax.Root))
            return [];

        return [new("creates " + RuleGuards.Shown(created.Type) + " and never throws it", "throw " + RuleGuards.Shown(created))];
    }

    private static ImmutableArray<RuleHit> Vague(SyntaxNode node, RuleContext context) => ExceptionSyntax.Created(node) is { } created
        ?
        [
            .. VagueTypes
                .Where(row => Creates(created, row.Type, context))
                .Select(static row => new RuleHit("throws " + row.Type[(row.Type.LastIndexOf('.') + 1)..] + ", which no caller can catch on its own", row.Fix)),
        ]
        : [];

    private static bool Creates(BaseObjectCreationExpressionSyntax created, string fullName, RuleContext context) => context.Model is null
        ? created is not ObjectCreationExpressionSyntax typed || ExceptionSyntax.Names(typed.Type, fullName, context)
        : RuleGuards.IsNamed(context.TypeOf(created), fullName);
}
