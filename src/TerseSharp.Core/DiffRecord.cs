using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct DiffRecord(string Text, ISymbol? Symbol)
{
    public Document? Written { get; init; }

    public static async Task<string[]> RenderedAsync(LoadedWorkspace workspace, IReadOnlyList<DiffRecord> records, string ids, CancellationToken cancellationToken)
    {
        var lines = new string[records.Count];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, records.Count),
            ParallelWork.Options(cancellationToken),
            async (index, token) => lines[index] = await LineAsync(workspace, records[index], ids, token).ConfigureAwait(false)).ConfigureAwait(false);

        return lines;
    }

    private static async Task<string> LineAsync(LoadedWorkspace workspace, DiffRecord record, string ids, CancellationToken cancellationToken) =>
        record.Symbol is { } symbol
            ? string.Concat(record.Text, "  EXACT ", await NamedAsync(workspace, symbol, record.Written, ids, cancellationToken).ConfigureAwait(false))
            : record.Text;

    private static async Task<string> NamedAsync(LoadedWorkspace workspace, ISymbol symbol, Document? written, string ids, CancellationToken cancellationToken)
    {
        if (written is null)
            return await SymbolLookup.ShortestAsync(workspace, symbol, ids, cancellationToken).ConfigureAwait(false);

        return await WrittenReference.OfAsync(workspace, symbol, cancellationToken).ConfigureAwait(false)
            ?? await SymbolLookup.ShortestAsync(workspace, await BoundAsync(written, symbol, cancellationToken).ConfigureAwait(false), ids, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<ISymbol> BoundAsync(Document written, ISymbol symbol, CancellationToken cancellationToken)
    {
        var node = await symbol.DeclaringSyntaxReferences[0].GetSyntaxAsync(cancellationToken).ConfigureAwait(false);
        var model = await written.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);

        return model?.GetDeclaredSymbol(node, cancellationToken) ?? symbol;
    }
}
