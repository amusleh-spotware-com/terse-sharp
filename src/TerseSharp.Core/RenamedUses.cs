using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal static class RenamedUses
{
    private const string Rename = "rename_symbol";

    public static async Task<DocumentId[]> AnalyzedAsync(string tool, PolicyTarget before, PolicyTarget after, CancellationToken cancellationToken)
    {
        if (tool is not Rename)
            return [.. after.Changed];

        List<DocumentId> declaring = [with(after.Changed.Count)];

        foreach (var id in after.Changed)
        {
            if (!await IsUseOnlyAsync(before.Solution.GetDocument(id), after.Solution.GetDocument(id), cancellationToken).ConfigureAwait(false))
                declaring.Add(id);
        }

        return [.. declaring];
    }

    public static string? Note(int analyzed, int changed) => analyzed == changed
        ? null
        : string.Create(CultureInfo.InvariantCulture, $"analyzers judged {analyzed} of {changed} file(s) of this rename - the others only use the new name");

    private static async Task<bool> IsUseOnlyAsync(Document? before, Document? after, CancellationToken cancellationToken)
    {
        if (before is null || after is null || await before.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
            return false;

        var changes = await after.GetTextChangesAsync(before, cancellationToken).ConfigureAwait(false);

        return changes.All(change => IsUse(root, change.Span));
    }

    private static bool IsUse(SyntaxNode root, TextSpan span) =>
        IsUse(root.FindToken(span.Start)) || (span.IsEmpty && span.Start > 0 && IsUse(root.FindToken(span.Start - 1)));

    private static bool IsUse(SyntaxToken token) => token.IsKind(SyntaxKind.IdentifierToken) && token.Parent is SimpleNameSyntax;
}
