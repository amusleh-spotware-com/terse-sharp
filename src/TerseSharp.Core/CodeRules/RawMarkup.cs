using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class RawMarkup
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not ExpressionSyntax raw || ValueOf(raw) is not { } value)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return RuleGuards.IsNamed(context.TypeOf(raw), "Microsoft.AspNetCore.Components.MarkupString") && !SafeMarkup.IsSafe(value, context)
            ? [new("MarkupString writes " + RuleGuards.Shown(value) + " to the page as HTML, script included", "render the text itself so it is encoded, or sanitize it first") { Advisory = true }]
            : [];
    }

    private static ExpressionSyntax? ValueOf(ExpressionSyntax raw) => raw switch
    {
        CastExpressionSyntax cast when IsMarkup(cast.Type) => cast.Expression,
        ObjectCreationExpressionSyntax { ArgumentList.Arguments: [var only] } created when IsMarkup(created.Type) => only.Expression,
        _ => null,
    };

    private static bool IsMarkup(TypeSyntax type) => type.ToString().EndsWith("MarkupString", StringComparison.Ordinal);
}
