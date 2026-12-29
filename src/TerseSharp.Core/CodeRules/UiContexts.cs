using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiContexts
{
    private static readonly ImmutableArray<string> Reusable =
    [
        "System.Windows.Controls.UserControl",
        "Avalonia.Controls.UserControl",
        "Microsoft.UI.Xaml.Controls.UserControl",
        "Microsoft.Maui.Controls.ContentView",
    ];

    private static readonly ImmutableArray<string> Registered =
    [
        "System.Windows.DependencyProperty",
        "Avalonia.AvaloniaProperty",
        "Microsoft.UI.Xaml.DependencyProperty",
        "Microsoft.Maui.Controls.BindableProperty",
    ];

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.UiCode, [SyntaxKind.SimpleAssignmentExpression], BoundToItself)];

    private static ImmutableArray<RuleHit> BoundToItself(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax { Right: ThisExpressionSyntax, Parent: not InitializerExpressionSyntax } set || !IsOwnContext(set.Left))
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        return UiTypes.Owner(set, context) is { } owner && Reusable.Any(type => RuleGuards.IsOrDerivesFrom(owner, type)) && OffersProperties(owner)
            ? [new(RuleGuards.Shown(set) + " breaks the bindings its users set on " + owner.Name, "set the " + CallSyntax.NameOf(set.Left) + " of the root element inside " + owner.Name + " instead") { Advisory = true }]
            : [];
    }

    private static bool IsOwnContext(ExpressionSyntax target) =>
        CallSyntax.NameOf(target) is "DataContext" or "BindingContext" && CallSyntax.ReceiverOf(target) is null or ThisExpressionSyntax;

    private static bool OffersProperties(INamedTypeSymbol owner) => owner
        .GetMembers()
        .Any(static member => member is IFieldSymbol { IsStatic: true, DeclaredAccessibility: Accessibility.Public } field && Registered.Any(type => RuleGuards.IsOrDerivesFrom(field.Type, type)));
}
