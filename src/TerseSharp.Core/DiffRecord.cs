using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct DiffRecord(string Text, ISymbol? Symbol)
{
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
            ? string.Concat(record.Text, "  EXACT ", await SymbolLookup.ShortestAsync(workspace, symbol, ids, cancellationToken).ConfigureAwait(false))
            : record.Text;
}
