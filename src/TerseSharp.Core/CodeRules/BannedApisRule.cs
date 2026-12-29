using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class BannedApisRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.BannedApis, [SyntaxKind.IdentifierName, SyntaxKind.GenericName], Named),
        new(PolicyRule.BannedApis, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression, SyntaxKind.ElementAccessExpression, SyntaxKind.PredefinedType], Unnamed),
        new(PolicyRule.BannedApis, [SyntaxKind.CompilationUnit], DeadBanIds.Judge),
    ];

    private static ImmutableArray<RuleHit> Named(SyntaxNode node, RuleContext context) =>
        node is SimpleNameSyntax { IsVar: false } name && BanIndex.For(context).MayName(name.Identifier.ValueText) && !IsNameOnly(name)
            ? Judged(name, context)
            : [];

    private static ImmutableArray<RuleHit> Unnamed(SyntaxNode node, RuleContext context) =>
        BanIndex.For(context).MayHold(node) ? Judged(node, context) : [];

    private static ImmutableArray<RuleHit> Judged(SyntaxNode node, RuleContext context)
    {
        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(node) is { } symbol ? BanVerdict.Judge(node, symbol, context) : [];
    }

    private static bool IsNameOnly(SimpleNameSyntax name) => name.Ancestors()
        .OfType<InvocationExpressionSyntax>()
        .Any(static call => call.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" });
}
