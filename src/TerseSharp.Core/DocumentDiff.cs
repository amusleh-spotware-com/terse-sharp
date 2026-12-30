using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public sealed record DocumentDiff(string Path, string Text, int ChangedLines, string Schema = "", bool Created = false)
{
    public static async Task<DocumentDiff?> CreateAsync(
        SolutionChange change,
        DocumentId id,
        bool priced,
        CancellationToken cancellationToken)
    {
        var original = change.Before.GetDocument(id);
        var updated = change.After.GetDocument(id);

        if (updated is null)
            return null;

        var originalText = original is null ? string.Empty : await Read(original, cancellationToken).ConfigureAwait(false);
        var updatedText = await Read(updated, cancellationToken).ConfigureAwait(false);

        if (string.Equals(originalText, updatedText, StringComparison.Ordinal))
            return null;

        var path = updated.FilePath ?? updated.Name;
        var report = UnifiedDiff.Report(PositionFormat.Relative(change.Root, path), originalText, updatedText);

        return new DocumentDiff(path, report.Text, report.ChangedLines, priced ? await SchemaAsync(original, updated, updatedText, cancellationToken).ConfigureAwait(false) : string.Empty, original is null && !File.Exists(path));
    }

    private static async Task<string> Read(Document document, CancellationToken cancellationToken)
    {
        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);

        return text.ToString();
    }

    private static async Task<string> SchemaAsync(Document? original, Document updated, string updatedText, CancellationToken cancellationToken) =>
            updatedText.Contains("McpServerTool", StringComparison.Ordinal)
                ? await ToolSchemaEstimate.TrailerAsync(original, updated, cancellationToken).ConfigureAwait(false)
                : string.Empty;
}

public sealed record SolutionChange(Solution Before, Solution After, IReadOnlyList<DocumentId> Changed, string Root);

public sealed record EditOptions(string Tool, bool DryRun, bool AllowErrors, bool Verbose = false, System.Collections.Immutable.ImmutableArray<string> Usings = default, System.Collections.Immutable.ImmutableArray<string> Add = default, string? AddTo = null, bool Rename = false, bool AllowPolicy = false, MemberPlacement? Placement = null, string? Path = null, bool Restored = false, IReadOnlyList<MarkupRevision>? Markup = null);
