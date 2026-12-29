using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UndisposedExits
{
    public static bool IsLate(ExpressionSyntax created) =>
        LifetimeLocal.Holding(created) is { Stays: true } local
        && Released(local) is { } released
        && HasExitBefore(released, local);

    private static IdentifierNameSyntax? Released(LifetimeLocal local)
    {
        var first = local.References.FirstOrDefault(static reference => LifetimeUses.Classify(reference) is LifetimeUse.Release);

        return first is null || first.Ancestors().Any(static ancestor => ancestor is FinallyClauseSyntax or CatchClauseSyntax) ? null : first;
    }

    private static bool HasExitBefore(IdentifierNameSyntax released, LifetimeLocal local) => local.Block
        .DescendantNodes()
        .Where(node => node.SpanStart > local.Declared.Span.End && node.Span.End < released.SpanStart)
        .Where(node => LifetimeScope.Function(node) == LifetimeScope.Function(local.Declared))
        .Any(node => Leaves(node, local) && !IsNullGuarded(node, local));

    private static bool Leaves(SyntaxNode node, LifetimeLocal local) => node switch
    {
        ReturnStatementSyntax => true,
        ThrowStatementSyntax => !Inside(node, local).OfType<TryStatementSyntax>().Any(),
        ContinueStatementSyntax => node.Ancestors().FirstOrDefault(IsLoop)?.Span.Contains(local.Declared.Span) is true,
        _ => false,
    };

    private static bool IsLoop(SyntaxNode node) =>
        node is CommonForEachStatementSyntax or ForStatementSyntax or WhileStatementSyntax or DoStatementSyntax;

    private static bool IsNullGuarded(SyntaxNode node, LifetimeLocal local) => Inside(node, local)
        .OfType<IfStatementSyntax>()
        .SelectMany(branch => LifetimeScope.Named([branch.Condition], local.Name))
        .Any(static checkedName => LifetimeUses.Member(LifetimeScope.Whole(checkedName)) is null);

    private static IEnumerable<SyntaxNode> Inside(SyntaxNode node, LifetimeLocal local) =>
        node.Ancestors().TakeWhile(ancestor => ancestor != local.Block);
}
