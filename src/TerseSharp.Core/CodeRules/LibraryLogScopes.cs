using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core.CodeRules;

internal static class LibraryLogScopes
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.LibraryMisuse, [SyntaxKind.ExpressionStatement, SyntaxKind.ArrowExpressionClause], Unclosed)];

    private static ImmutableArray<RuleHit> Unclosed(SyntaxNode node, RuleContext context)
    {
        if (LibraryNames.DroppedOrDiscarded(node) is not { } call || CallSyntax.NameOf(call.Expression) is not "BeginScope")
            return [];

        return context.Model is null || LibraryNames.IsIn(context.SymbolOf(call), "Microsoft.Extensions.Logging")
            ? [new("nothing closes the scope of " + CallSyntax.TextOf(call.Expression) + ", so later log lines carry it too", "using var scope = " + CallSyntax.TextOf(call))]
            : [];
    }
}
