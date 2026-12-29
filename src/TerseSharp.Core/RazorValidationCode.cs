using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.Core;

internal static class RazorValidationCode
{
    private static readonly FrozenDictionary<SyntaxKind, ImmutableArray<CodeRule>> Judges = BlazorRule.Rules
        .SelectMany(static rule => rule.Kinds.Select(kind => (Kind: kind, Rule: rule)))
        .GroupBy(static entry => entry.Kind, static entry => entry.Rule)
        .ToFrozenDictionary(static group => group.Key, static group => group.ToImmutableArray());

    public static IEnumerable<RazorFinding> Judge(RazorValidationPage page, CancellationToken cancellationToken) =>
        page is { Tags.Compilation: { } compilation, Component: { } component }
            ? component.DeclaringSyntaxReferences
                .Where(declared => compilation.ContainsSyntaxTree(declared.SyntaxTree))
                .SelectMany(declared => Judged(page, declared.GetSyntax(cancellationToken), ContextOf(compilation, declared.SyntaxTree, cancellationToken)))
            : [];

    private static RuleContext ContextOf(Compilation compilation, SyntaxTree tree, CancellationToken cancellationToken) =>
        new(PolicyOptions.Off, compilation.GetSemanticModel(tree)) { Path = tree.FilePath, Compilations = [compilation], Token = cancellationToken };

    private static IEnumerable<RazorFinding> Judged(RazorValidationPage page, SyntaxNode declaration, RuleContext context) => declaration
        .DescendantNodes()
        .Where(static node => Judges.ContainsKey(node.Kind()))
        .SelectMany(node => Judges[node.Kind()].SelectMany(rule => rule.Judge(node, context)).Select(hit => Located(page, hit.At ?? node, hit)))
        .OfType<RazorFinding>();

    private static RazorFinding? Located(RazorValidationPage page, SyntaxNode node, RuleHit hit)
    {
        var span = node.GetLocation().GetMappedLineSpan();

        return PathBoundary.SameFile(span.Path, page.Document.Path)
            ? new RazorFault("RZR019", page.Component?.Name ?? "component", "COMPONENT_CODE", hit.Measured + " - " + hit.Fix).PlacedOn(page, span.StartLinePosition.Line + 1)
            : null;
    }
}
