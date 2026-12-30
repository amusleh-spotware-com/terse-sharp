using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal sealed class SurfaceMeaning(SemanticModel model, CancellationToken cancellationToken)
{
    private readonly Dictionary<SyntaxNode, string> holders = [];
    private readonly Dictionary<string, int> counted = [with(StringComparer.Ordinal)];
    private readonly Dictionary<string, BoundName> bound = [with(StringComparer.Ordinal)];

    public static async Task<SyntaxNode[]> MovedAsync(EditedProject project, IReadOnlyList<DocumentId> changed, CancellationToken cancellationToken)
    {
        List<SyntaxNode> moved = [];

        foreach (var id in changed.Where(id => id.ProjectId == project.After.Id))
        {
            var before = await ReadAsync(project.Before.GetDocument(id), cancellationToken).ConfigureAwait(false);
            var after = await ReadAsync(project.After.GetDocument(id), cancellationToken).ConfigureAwait(false);

            moved.AddRange(after.Where(entry => before.TryGetValue(entry.Key, out var held) && !string.Equals(held.Meaning, entry.Value.Meaning, StringComparison.Ordinal)).Select(static entry => entry.Value.Name));
        }

        return [.. moved];
    }

    private static async Task<Dictionary<string, BoundName>> ReadAsync(Document? document, CancellationToken cancellationToken)
    {
        if (document is null || await document.ModelAsync(cancellationToken).ConfigureAwait(false) is not { } model)
            return [];

        return new SurfaceMeaning(model, cancellationToken).Read(await model.SyntaxTree.GetRootAsync(cancellationToken).ConfigureAwait(false));
    }

    private Dictionary<string, BoundName> Read(SyntaxNode root)
    {
        foreach (var name in SurfaceNames.Written(root))
            bound[Numbered(Holder(name))] = new(name, Meaning(name));

        return bound;
    }

    private string Holder(SyntaxNode name)
    {
        if (name.FirstAncestorOrSelf<MemberDeclarationSyntax>() is not { } holder)
            return string.Empty;

        if (!holders.TryGetValue(holder, out var known))
            holders[holder] = known = Numbered(AlteredNames.Path(holder) + "|" + SurfaceNames.Text(holder));

        return known;
    }

    private string Numbered(string text)
    {
        var number = counted.GetValueOrDefault(text);

        counted[text] = number + 1;

        return string.Create(CultureInfo.InvariantCulture, $"{text}#{number}");
    }

    private string Meaning(SimpleNameSyntax name) => model.GetSymbolInfo(name, cancellationToken) switch
    {
        { Symbol: { } symbol } => Named(symbol),
        { CandidateSymbols: var candidates } => "?" + string.Join('|', candidates.Select(Named)),
    };

    private static string Named(ISymbol symbol) =>
        (symbol.GetDocumentationCommentId() ?? symbol.ToDisplayString()) + "@" + symbol.ContainingAssembly?.Name;

    private readonly record struct BoundName(SyntaxNode Name, string Meaning);
}
