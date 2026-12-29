using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core.CodeRules;

internal static class ProjectWrites
{
    private static readonly ConditionalWeakTable<SyntaxTree, FrozenDictionary<string, ImmutableArray<TextSpan>>> Known = [];

    public static bool Changes(ISymbol member, RuleContext context) =>
        context.Model is { } model && model.Compilation.SyntaxTrees.Any(tree => ChangesIn(tree, member, model, context.Token));

    public static bool SetsLater(IPropertySymbol property, RuleContext context) => IsBound(property, context) || Changes(property, context);

    public static bool SeesEveryUse(ISymbol member) =>
        IsAny(member, Accessibility.Private) || (IsAny(member, Accessibility.Internal) && !HasFriends(member.ContainingAssembly));

    private static bool IsBound(IPropertySymbol property, RuleContext context) =>
        property.ContainingType.DeclaredAccessibility is Accessibility.Public && context.References("System.Windows.DependencyObject");

    private static bool ChangesIn(SyntaxTree tree, ISymbol member, SemanticModel model, CancellationToken token)
    {
        if (!Known.GetValue(tree, Collected).TryGetValue(member.Name, out var spans))
            return false;

        var root = tree.GetRoot(token);
        var own = tree == model.SyntaxTree ? model : model.Compilation.GetSemanticModel(tree);

        return spans.Any(span => SymbolEqualityComparer.Default.Equals(own.GetSymbolInfo(root.FindNode(span, getInnermostNodeForTie: true), token).Symbol?.OriginalDefinition, member));
    }

    private static FrozenDictionary<string, ImmutableArray<TextSpan>> Collected(SyntaxTree tree) => NameWrites
        .Changed(tree.GetRoot())
        .GroupBy(CallSyntax.NameOf, static target => target.Span, StringComparer.Ordinal)
        .ToFrozenDictionary(static group => group.Key, static group => group.ToImmutableArray(), StringComparer.Ordinal);

    private static bool IsAny(ISymbol symbol, Accessibility level) =>
        symbol.DeclaredAccessibility == level || (symbol.ContainingType is { } owner && IsAny(owner, level));

    private static bool HasFriends(IAssemblySymbol assembly) =>
        assembly.GetAttributes().Any(static attribute => attribute.AttributeClass?.Name is nameof(InternalsVisibleToAttribute));
}
