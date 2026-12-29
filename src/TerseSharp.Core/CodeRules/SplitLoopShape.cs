using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SplitLoopShape
{
    public static CodeRule Rule { get; } = new(PolicyRule.CopyToLook, [SyntaxKind.ForEachStatement], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not ForEachStatementSyntax { Expression: InvocationExpressionSyntax split } loop || !SplitCall.IsCandidate(split) || SpanMembers.Waits(loop.Statement))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        if (!CanWalk(split, context) || !OnlyLooks(loop, context))
            return [];

        var text = RuleGuards.Shown(SplitCall.TextOf(split));

        var span = FreeName.Near(split, "span");

        return [new("builds a string for every part of " + text + " only to read it", "var " + span + " = " + SplitCall.WrittenText(split) + ".AsSpan(); foreach (var range in " + span + ".Split(" + SplitCall.SeparatorOf(split) + ")), and read " + span + "[range]")];
    }

    private static bool CanWalk(InvocationExpressionSyntax split, RuleContext context) =>
        SplitCall.CutsText(split, context) && SplitCall.HasSpanForm(split, nameof(string.Split), context) && SpanMembers.AllowsLocal(split, context);

    private static bool OnlyLooks(ForEachStatementSyntax loop, RuleContext context)
    {
        ExpressionSyntax[] uses =
        [
            .. loop.Statement.DescendantNodes()
                .OfType<IdentifierNameSyntax>()
                .Where(name => string.Equals(name.Identifier.ValueText, loop.Identifier.ValueText, StringComparison.Ordinal) && context.SymbolOf(name) is ILocalSymbol),
        ];

        return uses.Length > 0 && uses.All(use => !IsCaptured(use, loop) && IsLook(use, context));
    }

    private static bool IsCaptured(ExpressionSyntax use, ForEachStatementSyntax loop) => use.Ancestors()
        .TakeWhile(outer => outer != loop)
        .Any(static outer => outer is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);

    private static bool IsLook(ExpressionSyntax use, RuleContext context) =>
        IsCharacter(use, context) || ParsedText.IsParsed(use, context) || TextLook.Rewritten(use, "part", context) is not null;

    private static bool IsCharacter(ExpressionSyntax use, RuleContext context) =>
        use.Parent is ElementAccessExpressionSyntax access && access.Expression == use && context.TypeOf(access) is { SpecialType: SpecialType.System_Char };
}
