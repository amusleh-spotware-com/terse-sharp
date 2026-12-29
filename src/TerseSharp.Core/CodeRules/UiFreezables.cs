using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiFreezables
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.UiCode, [SyntaxKind.InvocationExpression], Unfrozen)];

    private static ImmutableArray<RuleHit> Unfrozen(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: AnonymousFunctionExpressionSyntax work }, ..] } call || CallSyntax.NameOf(call.Expression) is not "Run")
            return [];

        if (context.Model is null)
            return ReturnedFrom(work).Any() ? TypeFacts.Candidate : [];

        return TaskTypes.IsTask(context.SymbolOf(call)?.ContainingType) && ReturnedFrom(work).FirstOrDefault(value => IsUnfrozen(value, work, context)) is { } returned
            ? [new("Task.Run returns an unfrozen " + context.TypeOf(returned)?.Name + ", which only the thread that made it can use", FixOf(returned)) { At = returned }]
            : [];
    }

    private static IEnumerable<ExpressionSyntax> ReturnedFrom(AnonymousFunctionExpressionSyntax work) => work.ExpressionBody is { } value
        ? [value]
        : work.DescendantNodes()
            .OfType<ReturnStatementSyntax>()
            .Where(step => AsyncScope.FunctionOf(step) == work)
            .Select(static step => step.Expression)
            .OfType<ExpressionSyntax>();

    private static bool IsUnfrozen(ExpressionSyntax value, SyntaxNode work, RuleContext context) =>
        RuleGuards.IsOrDerivesFrom(context.TypeOf(value), "System.Windows.Freezable") && value switch
        {
            BaseObjectCreationExpressionSyntax => true,
            IdentifierNameSyntax name => StaysUnfrozen(name, work, context),
            _ => false,
        };

    private static bool StaysUnfrozen(IdentifierNameSyntax name, SyntaxNode work, RuleContext context) =>
        UiSyntax.CreatedLocal(name) is { } created
        && work.Span.Contains(created.Span)
        && !LocalUses.UsesOf(created, context).Any(MayFreeze);

    private static bool MayFreeze(IdentifierNameSyntax use) => use.Parent is MemberAccessExpressionSyntax access
        ? access.Name.Identifier.ValueText is "Freeze"
        : use.Parent is not ReturnStatementSyntax;

    private static string FixOf(ExpressionSyntax returned) => returned is IdentifierNameSyntax
        ? "call " + returned + ".Freeze() before the return"
        : "keep it in a local and call Freeze() on it before the return";
}
