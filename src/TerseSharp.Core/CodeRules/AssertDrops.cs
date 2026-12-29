using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AssertDrops
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.TestStrength, [SyntaxKind.ExpressionStatement, SyntaxKind.ArrowExpressionClause], Unfinished),
        new(PolicyRule.TestStrength, [SyntaxKind.ExpressionStatement, SyntaxKind.ArrowExpressionClause], Unread),
    ];

    private static ImmutableArray<RuleHit> Unfinished(SyntaxNode node, RuleContext context)
    {
        if (LibraryNames.Dropped(node) is not { ArgumentList.Arguments.Count: 0 } call || CallSyntax.NameOf(call.Expression) is not "Should")
            return [];

        if (context.Model is not null && !TestLibraries.IsFluent(context.SymbolOf(call)))
            return [];

        var started = CallSyntax.TextOf(call);

        return [new(started + " checks nothing by itself", started + ".Be(expected)")];
    }

    private static ImmutableArray<RuleHit> Unread(SyntaxNode node, RuleContext context)
    {
        if (DroppedCall.ValueOf(node) is not { } dropped || Recorded(dropped) is not { } call || IsChecked(node))
            return [];

        if (context.Model is not null && !RuleGuards.IsNamed(context.SymbolOf(call)?.ContainingType, "Xunit.Record"))
            return [];

        return
        [
            new(
                "the exception " + OperandSyntax.OneLine(call.Expression) + " returns is dropped, so the test passes whatever is thrown",
                "Assert.Null(" + OperandSyntax.OneLine(dropped) + ")"),
        ];
    }

    private static bool IsChecked(SyntaxNode node) => node is StatementSyntax statement && TestMarkers.Follow(statement);

    private static InvocationExpressionSyntax? Recorded(ExpressionSyntax expression) => expression switch
    {
        InvocationExpressionSyntax call when CallSyntax.NameOf(call.Expression) is "Exception" => call,
        AwaitExpressionSyntax awaited when CallSyntax.Unwrapped(awaited.Expression) is InvocationExpressionSyntax call && CallSyntax.NameOf(call.Expression) is "ExceptionAsync" => call,
        _ => null,
    };
}
