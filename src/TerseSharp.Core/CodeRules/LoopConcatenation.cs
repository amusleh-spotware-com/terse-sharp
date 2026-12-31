using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LoopConcatenation
{
    public static CodeRule Rule { get; } = new(PolicyRule.ExtraCopy, [SyntaxKind.AddAssignmentExpression], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax { Left: IdentifierNameSyntax text, Parent: ExpressionStatementSyntax statement } add || EnclosingLoop.Around(add) is not { } loop || EnclosingLoop.EndsAfter(statement))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        if (!IsText(text, context) || !OnlyGrows(text, loop, context))
            return [];

        return [HexTextShape.HitOf(add.Right, context) ?? Grown(text, add.Right, context)];
    }

    private static RuleHit Grown(IdentifierNameSyntax text, ExpressionSyntax added, RuleContext context) => new(
        "copies all of " + RuleGuards.Shown(text) + " on every round of the loop",
        "declare a StringBuilder before the loop, call builder." + TextParts.Appended(TextParts.PartsOf(added, context)) + " here, and builder.ToString() after the loop");

    private static bool IsText(IdentifierNameSyntax text, RuleContext context) =>
        context.TypeOf(text) is { SpecialType: SpecialType.System_String } && context.SymbolOf(text) is ILocalSymbol or IParameterSymbol or IFieldSymbol;

    private static bool OnlyGrows(IdentifierNameSyntax text, SyntaxNode loop, RuleContext context) =>
        context.SymbolOf(text) is { } symbol && !EnclosingLoop.Declares(loop, symbol) && EnclosingLoop.UsesOf(loop, symbol, context).All(IsGrowth);

    private static bool IsGrowth(IdentifierNameSyntax use) => use.Parent switch
    {
        AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.AddAssignmentExpression } add => add.Left == use,
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(string.Length) } access => access.Expression == use,
        _ => false,
    };
}
