using System.Buffers;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TestChecks
{
    private static readonly SearchValues<string> RunIsEnough = SearchValues.Create(
        ["throw", "exception", "crash", "smoke", "succe", "error", "hang", "deadlock", "compile", "noop"],
        StringComparison.OrdinalIgnoreCase);

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.TestStrength, [SyntaxKind.MethodDeclaration], Unchecked)];

    private static ImmutableArray<RuleHit> Unchecked(SyntaxNode node, RuleContext context)
    {
        if (node is not MethodDeclarationSyntax { Body: { } body } method || !IsSuspect(method, body))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        if (context.DeclaredBy(method) is not IMethodSymbol test || TestLibraries.MarkOf(test) is not { } mark || TestHelpers.Check(method, test, context))
            return [];

        return body.Statements.Count is 0
            ? [new(test.Name + " is empty, so it always passes", "write the check, or delete the test") { Advisory = true }]
            : Untested(test.Name, Lost(body, context), mark);
    }

    private static ImmutableArray<RuleHit> Untested(string test, VariableDeclaratorSyntax? lost, string mark) => lost is null
        ? []
        : [new(test + " checks nothing: " + lost.Identifier.ValueText + " is computed and never tested", TestLibraries.CheckOf(mark, lost.Identifier.ValueText)) { At = lost, Advisory = true }];

    private static bool IsSuspect(MethodDeclarationSyntax method, BlockSyntax body) =>
        TestLibraries.LooksLikeTest(method) && !IsMeant(method) && ShowsNoCheck(method, body);

    private static bool ShowsNoCheck(MethodDeclarationSyntax method, BlockSyntax body) =>
        !TestMarkers.Asserts(method) && (body.Statements.Count is 0 || Computed(body).Any());

    private static bool IsMeant(MethodDeclarationSyntax method) =>
        method.Identifier.ValueText.AsSpan().ContainsAny(RunIsEnough)
        || method.DescendantTrivia().Any(IsReason)
        || method.AttributeLists.SelectMany(static list => list.DescendantNodes()).Any(IsSwitchedOff);

    private static bool IsReason(SyntaxTrivia trivia) =>
        (trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia)) && trivia.ToString().AsSpan().ContainsAny(RunIsEnough);

    private static bool IsSwitchedOff(SyntaxNode node) => node is SimpleNameSyntax { Identifier.ValueText: var name }
        && (name is "Ignore" or "Explicit" || name.StartsWith("Skip", StringComparison.Ordinal));

    private static IEnumerable<VariableDeclaratorSyntax> Computed(BlockSyntax body) => ExceptionSyntax.Within(body)
        .OfType<LocalDeclarationStatementSyntax>()
        .Where(static local => local.UsingKeyword.IsKind(SyntaxKind.None))
        .SelectMany(static local => local.Declaration.Variables)
        .Where(static variable => variable.Initializer is { Value: InvocationExpressionSyntax or AwaitExpressionSyntax });

    private static VariableDeclaratorSyntax? Lost(BlockSyntax body, RuleContext context) =>
        Computed(body).FirstOrDefault(variable => LocalUses.UsesOf(variable, context).All(use => IsPrinted(use, context)));

    private static bool IsPrinted(IdentifierNameSyntax use, RuleContext context) =>
        use.FirstAncestorOrSelf<StatementSyntax>() is ExpressionStatementSyntax { Expression: InvocationExpressionSyntax call }
        && context.SymbolOf(call) is IMethodSymbol { Name: "Write" or "WriteLine", ContainingType.Name: "Console" or "Debug" or "Trace" or "ITestOutputHelper" or "TestContext" };
}
