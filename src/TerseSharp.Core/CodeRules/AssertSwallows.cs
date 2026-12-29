using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AssertSwallows
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.TestStrength, [SyntaxKind.TryStatement], Swallowed)];

    private static ImmutableArray<RuleHit> Swallowed(SyntaxNode node, RuleContext context)
    {
        if (node is not TryStatementSyntax guard || !Swallows(guard, context) || IsAnswered(guard))
            return [];

        return FirstCheck(guard, context) is { } check
            ? [new("a catch swallows the failure of " + OperandSyntax.OneLine(check.Expression) + ", so it cannot fail the test", Repair(check)) { At = check }]
            : [];
    }

    private static bool Swallows(TryStatementSyntax guard, RuleContext context) =>
        !guard.Catches.Any(ExceptionSyntax.Throws) && guard.Catches.Any(clause => IsSilent(clause) && ExceptionSyntax.CatchesAll(clause, context));

    private static bool IsSilent(CatchClauseSyntax clause) => clause.Filter is null && clause.Block.Statements.All(IsQuiet);

    private static bool IsQuiet(StatementSyntax statement) => statement switch
    {
        EmptyStatementSyntax or ReturnStatementSyntax { Expression: null } => true,
        ExpressionStatementSyntax { Expression: InvocationExpressionSyntax call } => IsPrint(CallSyntax.NameOf(call.Expression)),
        _ => false,
    };

    private static bool IsPrint(string name) => name is "Write" or "WriteLine" || name.StartsWith("Log", StringComparison.Ordinal);

    private static bool IsAnswered(TryStatementSyntax guard) =>
        ExceptionSyntax.Around(guard).Any(LibraryNames.IsLoop) || ExceptionSyntax.Within(guard.Block).Any(TellsResult);

    private static bool TellsResult(SyntaxNode node) => node switch
    {
        ReturnStatementSyntax => true,
        AssignmentExpressionSyntax { Left: IdentifierNameSyntax, Right: LiteralExpressionSyntax } => true,
        _ => node.IsKind(SyntaxKind.PostIncrementExpression) || node.IsKind(SyntaxKind.PreIncrementExpression),
    };

    private static InvocationExpressionSyntax? FirstCheck(TryStatementSyntax guard, RuleContext context) => ExceptionSyntax
        .Within(guard.Block)
        .OfType<InvocationExpressionSyntax>()
        .FirstOrDefault(call => context.Model is null ? TestMarkers.Asserts(call.Expression) : ThrowsOnFailure(context.SymbolOf(call)));

    private static bool ThrowsOnFailure(ISymbol? called) =>
        TestLibraries.IsAssertion(called) && called is not { ContainingType.Name: "Record" } && !LibraryNames.IsIn(called, TestLibraries.NUnit);

    private static string Repair(InvocationExpressionSyntax check) => CallSyntax.NameOf(check.Expression) is "Fail"
        ? "assert the exception with the Throws method of the framework instead of the try"
        : "delete the try, an exception fails the test by itself";
}
