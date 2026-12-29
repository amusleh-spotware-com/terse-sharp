using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LoopCounters
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not ForStatementSyntax { Declaration.Variables: [var counter, ..] } loop || !loop.Incrementors.Any(step => Mentions(step, counter)))
            return [];

        return
        [
            .. loop.Statement.DescendantNodes()
                .OfType<AnonymousFunctionExpressionSyntax>()
                .Where(handler => IsHandler(handler, context))
                .Select(handler => Captured(handler, counter, context))
                .OfType<IdentifierNameSyntax>()
                .Select(static captured => Hit(captured)),
        ];
    }

    private static RuleHit Hit(IdentifierNameSyntax captured) =>
        new("the event handler captures the loop counter " + captured + ", so every handler sees its last value", "copy it inside the loop, var current = " + captured + ", and use current in the handler")
        {
            At = captured,
            Advisory = true,
        };

    private static bool Mentions(ExpressionSyntax step, VariableDeclaratorSyntax counter) =>
        step.DescendantNodes().OfType<IdentifierNameSyntax>().Any(name => IsNamed(name, counter));

    private static bool IsNamed(IdentifierNameSyntax name, VariableDeclaratorSyntax counter) =>
        string.Equals(name.Identifier.ValueText, counter.Identifier.ValueText, StringComparison.Ordinal);

    private static bool IsHandler(AnonymousFunctionExpressionSyntax handler, RuleContext context) =>
        handler.Parent is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Create" } } call }
        && (context.Model is null || RuleGuards.IsNamed(context.SymbolOf(call)?.ContainingType, "Microsoft.AspNetCore.Components.EventCallbackFactory"));

    private static IdentifierNameSyntax? Captured(AnonymousFunctionExpressionSyntax handler, VariableDeclaratorSyntax counter, RuleContext context) => handler
        .DescendantNodes()
        .OfType<IdentifierNameSyntax>()
        .FirstOrDefault(name => IsNamed(name, counter) && (context.Model is null || SymbolEqualityComparer.Default.Equals(context.SymbolOf(name), context.DeclaredBy(counter))));
}
