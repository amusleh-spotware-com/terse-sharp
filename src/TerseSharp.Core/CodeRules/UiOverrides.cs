using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiOverrides
{
    private static readonly FrozenSet<string> Measuring = FrozenSet.Create(
        StringComparer.Ordinal, "System.Windows.FrameworkElement", "Avalonia.Layout.Layoutable", "Microsoft.UI.Xaml.FrameworkElement");

    private static readonly FrozenSet<string> Observed = FrozenSet.Create(
        StringComparer.Ordinal, "System.Windows.DependencyObject", "Avalonia.AvaloniaObject", "Microsoft.Maui.Controls.BindableObject");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.UiCode, [SyntaxKind.MethodDeclaration], Unmeasured),
        new(PolicyRule.UiCode, [SyntaxKind.MethodDeclaration], Unforwarded),
    ];

    private static ImmutableArray<RuleHit> Unmeasured(SyntaxNode node, RuleContext context)
    {
        if (node is not MethodDeclarationSyntax { Identifier.ValueText: "MeasureOverride", ParameterList.Parameters: [var available] } method || UiSizes.Returned(method, available.Identifier.ValueText) is not { } returned)
            return [];

        return context.Model is null || Overrides(method, Measuring, context) is not null
            ? [new("MeasureOverride returns " + available.Identifier.ValueText + ", which is infinite in a ScrollViewer or StackPanel", "return the size the content needs, such as the DesiredSize of the child after Measure") { At = returned }]
            : [];
    }

    private static ImmutableArray<RuleHit> Unforwarded(SyntaxNode node, RuleContext context)
    {
        if (node is not MethodDeclarationSyntax { Identifier.ValueText: "OnPropertyChanged", ParameterList.Parameters: [var change, ..] } method || !method.Modifiers.Any(SyntaxKind.OverrideKeyword) || CallsBase(method))
            return [];

        if (context.Model is not null && (Overrides(method, Observed, context) is not { } hidden || IsEmptyBase(hidden)))
            return [];

        return [new("OnPropertyChanged does not call the base, which then misses every property change", "start with base.OnPropertyChanged(" + change.Identifier.ValueText + ")")];
    }

    private static IMethodSymbol? Overrides(MethodDeclarationSyntax method, FrozenSet<string> roots, RuleContext context) =>
        context.DeclaredBy(method) is IMethodSymbol { OverriddenMethod: { } hidden } && roots.Contains(RuleGuards.FullName(UiTypes.FirstOf(hidden).ContainingType))
            ? hidden
            : null;

    private static bool IsEmptyBase(IMethodSymbol hidden) => RuleGuards.IsNamed(hidden.ContainingType, "Avalonia.AvaloniaObject");

    private static bool CallsBase(MethodDeclarationSyntax method) => method
        .DescendantNodes()
        .Any(static node => node is MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax, Name.Identifier.ValueText: "OnPropertyChanged" });
}
