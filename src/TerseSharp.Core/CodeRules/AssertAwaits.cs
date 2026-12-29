using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AssertAwaits
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.TestStrength, [SyntaxKind.ExpressionStatement, SyntaxKind.ArrowExpressionClause], Unawaited)];

    private static ImmutableArray<RuleHit> Unawaited(SyntaxNode node, RuleContext context)
    {
        if (LibraryNames.DroppedOrDiscarded(node) is not { } call || !NamesAsync(call.Expression))
            return [];

        if (context.Model is not null && !IsAsyncAssertion(call, context))
            return [];

        return
        [
            new(
                "nothing awaits " + OperandSyntax.OneLine(call.Expression) + ", so what it finds is lost",
                AsyncScope.AwaitFix(node, OperandSyntax.OneLine(call), context)),
        ];
    }

    private static bool NamesAsync(ExpressionSyntax callee) => callee
        .DescendantNodesAndSelf(static node => node is not BaseArgumentListSyntax)
        .OfType<SimpleNameSyntax>()
        .Any(static name => name.Identifier.ValueText.EndsWith("Async", StringComparison.Ordinal));

    private static bool IsAsyncAssertion(InvocationExpressionSyntax call, RuleContext context) =>
        TaskTypes.IsWork(context.TypeOf(call)) && TestLibraries.IsAssertion(context.SymbolOf(call));
}
