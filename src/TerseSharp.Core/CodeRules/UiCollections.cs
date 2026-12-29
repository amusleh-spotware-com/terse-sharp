using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiCollections
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.UiCode, UiStarts.Lambdas, Changed)];

    private static ImmutableArray<RuleHit> Changed(SyntaxNode node, RuleContext context)
    {
        if (BackgroundWork.StarterOf(node, context) is not { } starter || !ChangesIn(node).Any())
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        if (IsMarshalled(node, context) || ChangesIn(node).FirstOrDefault(change => IsBound(change, node, context)) is not { } bound)
            return [];

        return [new("changes " + RuleGuards.Shown(bound) + " in " + starter + ", off the UI thread", "collect the items there and change " + RuleGuards.Shown(bound) + " after the await") { At = bound, Advisory = true }];
    }

    private static IEnumerable<ExpressionSyntax> ChangesIn(SyntaxNode work) => work
        .DescendantNodes()
        .OfType<InvocationExpressionSyntax>()
        .Where(call => CallSyntax.NameOf(call.Expression) is "Add" or "Insert" or "Remove" or "RemoveAt" or "Clear" or "Move" && AsyncScope.FunctionOf(call) == work)
        .Where(static call => !call.Ancestors().Any(static outer => outer is LockStatementSyntax))
        .Select(static call => CallSyntax.ReceiverOf(call.Expression))
        .OfType<ExpressionSyntax>();

    private static bool IsMarshalled(SyntaxNode work, RuleContext context) =>
        UiSyntax.ReturnsToUi(work) || UiStarts.KeepsThread(work, context) || !IsWatched(work, context);

    private static bool IsWatched(SyntaxNode work, RuleContext context) => UiTypes.HasFramework(context)
        && work.FirstAncestorOrSelf<TypeDeclarationSyntax>() is { } type
        && !UiSyntax.Names(type, static name => name is "EnableCollectionSynchronization");

    private static bool IsBound(ExpressionSyntax changed, SyntaxNode work, RuleContext context) =>
        context.SymbolOf(changed) is IPropertySymbol { DeclaredAccessibility: not Accessibility.Private } property
        && RuleGuards.IsOrDerivesFrom(property.Type, "System.Collections.ObjectModel.ObservableCollection`1")
        && UiSyntax.IsShared(changed, work, context);
}
