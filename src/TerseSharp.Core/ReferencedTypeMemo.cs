using System.Collections.Concurrent;

namespace TerseSharp.Core;

internal readonly record struct NameRequest(string Text, string? Path, bool TypesOnly, bool Referenced);

internal static class ReferencedTypeMemo
{
    private const int MaxTypes = 64;

    private static readonly SettledMemo<ConcurrentDictionary<NameRequest, SymbolLookup.SymbolResolution>> Known = new();

    public static async Task<SymbolLookup.SymbolResolution> OfAsync(LoadedWorkspace workspace, NameRequest request, Func<Task<SymbolLookup.SymbolResolution>> resolve)
    {
        var held = Known.Find(workspace);

        if (held is not null && held.TryGetValue(request, out var known))
            return known;

        var moment = Known.Before(workspace);
        var resolution = await resolve().ConfigureAwait(false);

        if (IsReferenced(resolution) && moment == Known.Before(workspace))
            Remember(moment, Known.Find(workspace), request, resolution);

        return resolution;
    }

    private static void Remember(SettledMemo<ConcurrentDictionary<NameRequest, SymbolLookup.SymbolResolution>>.Moment moment, ConcurrentDictionary<NameRequest, SymbolLookup.SymbolResolution>? held, NameRequest request, SymbolLookup.SymbolResolution resolution)
    {
        var types = held is { Count: < MaxTypes } ? held : Known.Keep(moment, new());

        types[request] = resolution;
    }

    private static bool IsReferenced(SymbolLookup.SymbolResolution resolution) =>
        resolution.Symbol is { IsOk: true, Value: { } symbol } && MetadataSearch.IsMetadata(symbol);
}
