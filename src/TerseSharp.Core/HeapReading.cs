namespace TerseSharp.Core;

public readonly record struct HeapReading(long Allocated, long Survived, long Fragmented, long Committed, HeapReading.GcPass Last)
{
    private const long BytesPerMegabyte = 1024 * 1024;

    public static HeapReading Now() => FromLastCollection(GC.GetGCMemoryInfo(GCKind.Any), GC.GetTotalMemory(forceFullCollection: false));

    public string Describe(int reclaims, int deferred) => Last.Index is 0
        ? string.Create(CultureInfo.InvariantCulture, $"managed heap allocated={Allocated / BytesPerMegabyte}MB, no collection has run so nothing is known live, reclaims={reclaims} deferred={deferred}")
        : string.Create(CultureInfo.InvariantCulture, $"managed heap allocated={Allocated / BytesPerMegabyte}MB survivedLastGc={Survived / BytesPerMegabyte}MB fragmented={Fragmented / BytesPerMegabyte}MB committed={Committed / BytesPerMegabyte}MB lastGc=gen{Last.Generation}#{Last.Index} {Last.Scope} reclaims={reclaims} deferred={deferred}");

    private static HeapReading FromLastCollection(GCMemoryInfo last, long allocated) =>
        new(allocated, last.HeapSizeBytes - last.FragmentedBytes, last.FragmentedBytes, last.TotalCommittedBytes, new(last.Generation, last.Index, last.Compacted));

    public readonly record struct GcPass(int Generation, long Index, bool Compacted)
    {
        public string Scope => (Generation, Compacted) switch
        {
            ( < 2, _) => "(ephemeral - gen2 garbage still counts as survived)",
            (_, true) => "(full, compacted)",
            _ => "(full)",
        };
    }
}
