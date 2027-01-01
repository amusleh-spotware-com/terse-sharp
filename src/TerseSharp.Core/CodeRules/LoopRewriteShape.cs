using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LoopRewriteShape
{
    public static CodeRule Rule { get; } = new(PolicyRule.ExtraCopy, [SyntaxKind.SimpleAssignmentExpression], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (RewrittenBy(node) is not { } text || EnclosingLoop.Around(node) is not { } loop)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return IsKeptText(text, loop, context)
            ? [new("copies all of " + RuleGuards.Shown(text) + " on every round of the loop", "walk " + RuleGuards.Shown(text) + " once, and append each part that stays to a StringBuilder declared before the loop")]
            : [];
    }

    private static IdentifierNameSyntax? RewrittenBy(SyntaxNode node) => node is AssignmentExpressionSyntax
    {
        Left: IdentifierNameSyntax text,
        Right: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(string.Remove) or nameof(string.Insert), Expression: IdentifierNameSyntax read } },
        Parent: ExpressionStatementSyntax statement,
    } && string.Equals(text.Identifier.ValueText, read.Identifier.ValueText, StringComparison.Ordinal) && !EnclosingLoop.EndsAfter(statement)
        ? text
        : null;

    private static bool IsKeptText(IdentifierNameSyntax text, SyntaxNode loop, RuleContext context) =>
        context.TypeOf(text) is { SpecialType: SpecialType.System_String } && context.SymbolOf(text) is { } symbol && !EnclosingLoop.Declares(loop, symbol) && !EnclosingLoop.UsesOf(loop, symbol, context).Any(IsReplaced);

    private static bool Reads(ExpressionSyntax value, string name) => value.DescendantNodesAndSelf()
        .OfType<IdentifierNameSyntax>()
        .Any(read => string.Equals(read.Identifier.ValueText, name, StringComparison.Ordinal));

    private static bool IsReplaced(IdentifierNameSyntax use) => use.Parent switch
    {
        AssignmentExpressionSyntax write => write.Left == use && write.IsKind(SyntaxKind.SimpleAssignmentExpression) && !Reads(write.Right, use.Identifier.ValueText),
        ArgumentSyntax argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None),
        _ => false,
    };
}
