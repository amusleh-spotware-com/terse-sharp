using System.Collections.Frozen;
using System.Collections.Immutable;
using TerseSharp.Dashboard.Contracts;

namespace TerseSharp.Server.Dashboard;

internal readonly record struct HeldRepository(string Path, long Files);

internal sealed record HeldServer(long Bytes, ImmutableArray<HeldRepository> Repositories);

internal static class MemoryReports
{
    private const string Unheld = "No repository";

    public static async Task<MemoryReport> ReadAsync(string home, UsageSnapshot all, CancellationToken cancellationToken)
    {
        var measured = await ServerMemory.ReadAsync(home, cancellationToken).ConfigureAwait(false);
        List<HeldServer> servers = [with(measured.Count)];

        foreach (var (server, bytes) in measured.Where(static entry => entry.Server.Pid != Environment.ProcessId))
            servers.Add(new(bytes, await HeldAsync(server.Loaded ?? [], cancellationToken).ConfigureAwait(false)));

        return Report(servers, Recorded(all));
    }

    public static MemoryReport Report(IReadOnlyList<HeldServer> servers, FrozenSet<string> recorded) => new(
        servers.Sum(static server => server.Bytes),
        servers.Count,
        [
            .. servers.SelectMany(Split)
                .GroupBy(static part => part.Key, StringComparer.Ordinal)
                .OrderBy(static group => group.Key.Length is 0)
                .ThenByDescending(static group => group.Sum(static part => part.Amount))
                .Select(group => Row([.. group], recorded)),
        ]);

    private static async Task<ImmutableArray<HeldRepository>> HeldAsync(IReadOnlyList<LoadedRoot> loaded, CancellationToken cancellationToken)
    {
        var held = ImmutableArray.CreateBuilder<HeldRepository>(loaded.Count);

        foreach (var solution in loaded.Where(static solution => solution.Root is { Length: > 0 }))
            held.Add(new(await RepositoryIdentity.FindAsync(solution.Root, cancellationToken).ConfigureAwait(false), Math.Max(1, solution.Files)));

        return held.ToImmutable();
    }

    private static IEnumerable<Part> Split(HeldServer server) => server.Repositories.IsEmpty
        ? [new(string.Empty, Unheld, server.Bytes, IsEstimated: false)]
        : Shared([.. server.Repositories.GroupBy(static held => RepositoryIdentity.Key(held.Path), StringComparer.Ordinal).Select(Weight)], server.Bytes);

    private static Part Weight(IGrouping<string, HeldRepository> held) =>
        new(held.Key, RepositoryIdentity.Name(held.First().Path), held.Sum(static solution => solution.Files), IsEstimated: false);

    private static IEnumerable<Part> Shared(Part[] weights, long bytes)
    {
        var files = weights.Sum(static part => part.Amount);
        var counted = 0L;

        foreach (var part in weights)
        {
            var before = Portion(bytes, counted, files);

            counted += part.Amount;

            yield return part with { Amount = Portion(bytes, counted, files) - before, IsEstimated = weights.Length > 1 };
        }
    }

    private static long Portion(long bytes, long counted, long files) => (long)((Int128)bytes * counted / files);

    private static MemoryRow Row(Part[] parts, FrozenSet<string> recorded) => new(
        parts[0].Name,
        new(parts.Sum(static part => part.Amount), parts.Length, Array.Exists(parts, static part => part.IsEstimated)))
    {
        Key = recorded.Contains(parts[0].Key) ? parts[0].Key : null,
    };

    private static FrozenSet<string> Recorded(UsageSnapshot all) =>
        all.Calls.Select(static entry => entry.Call.Repository)
            .Concat(all.Blocks.Select(static block => block.Repository))
            .Distinct(StringComparer.Ordinal)
            .Select(RepositoryIdentity.Key)
            .ToFrozenSet(StringComparer.Ordinal);

    private readonly record struct Part(string Key, string Name, long Amount, bool IsEstimated);
}
