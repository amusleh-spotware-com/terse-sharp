using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiTypes
{
    public const string FormsControl = "System.Windows.Forms.Control";

    private static readonly ImmutableArray<(string Type, string Post)> Roots =
    [
        ("System.Windows.Threading.DispatcherObject", "Dispatcher.InvokeAsync"),
        (FormsControl, "BeginInvoke"),
        ("System.Windows.Forms.ToolStripItem", "BeginInvoke"),
        ("Avalonia.AvaloniaObject", "Dispatcher.UIThread.Post"),
        ("Microsoft.Maui.Controls.Element", "Dispatcher.Dispatch"),
        ("Microsoft.UI.Xaml.DependencyObject", "DispatcherQueue.TryEnqueue"),
    ];

    private static readonly ImmutableArray<string> Frameworks = ["System.Windows", "Avalonia", "Microsoft.Maui", "Microsoft.UI.Xaml"];

    public static string? PostOf(ITypeSymbol? type) => Roots.FirstOrDefault(root => RuleGuards.IsOrDerivesFrom(type, root.Type)).Post;

    public static bool HasFramework(RuleContext context) => Roots.Any(root => context.References(root.Type));

    public static bool IsThreadBound(ISymbol? member) =>
        member is IPropertySymbol { IsStatic: false } property && IsOwned(property.ContainingType) && ReachesControl(property);

    public static INamedTypeSymbol? Owner(SyntaxNode node, RuleContext context) =>
        node.FirstAncestorOrSelf<TypeDeclarationSyntax>() is { } type ? context.DeclaredBy(type) as INamedTypeSymbol : null;

    public static IMethodSymbol FirstOf(IMethodSymbol method) => method.OverriddenMethod is { } hidden ? FirstOf(hidden) : method;

    private static bool IsOwned(INamedTypeSymbol type) =>
        PostOf(type) is not null && !RuleGuards.IsOrDerivesFrom(type, "System.Windows.Freezable");

    private static bool ReachesControl(IPropertySymbol property) => IsFramework(property.ContainingType) ? !IsPlainTag(property) : IsStored(property);

    private static bool IsFramework(INamedTypeSymbol type) =>
        type.ContainingNamespace.ToDisplayString() is var space && Frameworks.Any(root => space.StartsWith(root, StringComparison.Ordinal));

    private static bool IsPlainTag(IPropertySymbol property) =>
        property.Name is "Tag" && property.ContainingType.ContainingNamespace.Name is "Forms";

    private static bool IsStored(IPropertySymbol property) => property.DeclaringSyntaxReferences
        .SelectMany(static part => part.GetSyntax().DescendantNodes())
        .OfType<InvocationExpressionSyntax>()
        .Any(static call => CallSyntax.NameOf(call.Expression) is "SetValue" or "SetAndRaise");
}
