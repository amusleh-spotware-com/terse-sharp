using System.Collections.Immutable;

namespace TerseSharp.Dashboard.Contracts;

public sealed record MemoryShare(long Bytes, int Servers, bool Estimated);

public sealed record MemoryRow(string Name, MemoryShare Share)
{
    public string? Key { get; init; }
}

public sealed record MemoryReport(long Bytes, int Servers, ImmutableArray<MemoryRow> Rows)
{
    public static MemoryReport None { get; } = new(0, 0, []);

    public MemoryShare? ShareOf(string repository) => Rows.FirstOrDefault(row => string.Equals(row.Key, repository, StringComparison.Ordinal))?.Share;
}
