using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class NestedConditionalShape
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not ConditionalExpressionSyntax outer || IsInner(outer) || Inner(outer) is not { } inner)
            return [];

        if (context.ConstantOf(outer).HasValue || RuleGuards.IsInQuery(outer, context))
            return [];

        var shown = OperandSyntax.OneLine(inner);

        return [new("nests " + shown + " in another conditional", Switched(outer, context) ?? "move " + shown + " into a method with a name")];
    }

    private static bool IsInner(ConditionalExpressionSyntax conditional) =>
        conditional.Ancestors().SkipWhile(static ancestor => ancestor is ParenthesizedExpressionSyntax).FirstOrDefault() is ConditionalExpressionSyntax;

    private static ConditionalExpressionSyntax? Inner(ConditionalExpressionSyntax outer) =>
        Nested(outer.WhenFalse) ?? Nested(outer.WhenTrue) ?? Nested(outer.Condition);

    private static ConditionalExpressionSyntax? Nested(ExpressionSyntax part) => OperandSyntax.Stripped(part) as ConditionalExpressionSyntax;

    private static string? Switched(ConditionalExpressionSyntax outer, RuleContext context)
    {
        ImmutableArray<ConditionalExpressionSyntax> links = [.. Links(outer)];

        if (links is not [_, .., var end] || links.Any(static link => Nested(link.WhenTrue) is not null))
            return null;

        return SwitchForm.From([.. links.Select(static link => new BranchArm(link.Condition, link.WhenTrue))], new BranchOutcome("", end.WhenFalse), context)?.Text;
    }

    private static IEnumerable<ConditionalExpressionSyntax> Links(ConditionalExpressionSyntax outer)
    {
        for (var current = outer; current is not null; current = Nested(current.WhenFalse))
            yield return current;
    }
}
