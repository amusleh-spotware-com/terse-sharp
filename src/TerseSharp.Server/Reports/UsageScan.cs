using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace TerseSharp.Server.Reports;

internal sealed record Usage(
    int Days,
    DateTimeOffset Until,
    int Sessions,
    IReadOnlyDictionary<string, int> Calls,
    IReadOnlyList<Sighting> Sightings,
    IReadOnlyCollection<string> Projects,
    int Unreadable,
    IReadOnlyList<LoggedCall> Logged)
{
    public int TotalCalls => Calls.Values.Sum();
}

internal static class UsageScan
{
    private static readonly int Parallelism = Math.Clamp(Environment.ProcessorCount, 1, 8);

    public static async Task<Usage> RunAsync(string home, IEnumerable<string> roots, int days, DateTimeOffset until, CancellationToken cancellationToken)
    {
        var since = until - TimeSpan.FromDays(days);
        var files = TranscriptFiles.Since(roots, since);
        var facts = new SessionFacts?[files.Length];
        var claimed = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);
        var options = new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellationToken };

        await Parallel.ForAsync(0, files.Length, options, async (index, token) =>
            facts[index] = await SessionAsync(files[index], since, claimed, token).ConfigureAwait(false)).ConfigureAwait(false);

        return Merged([.. facts.OfType<SessionFacts>()], days, until, await CallLog.ReadAsync(home, since, cancellationToken).ConfigureAwait(false));
    }

    private static async Task<SessionFacts?> SessionAsync(string path, DateTimeOffset since, ConcurrentDictionary<string, byte> claimed, CancellationToken cancellationToken)
    {
        var scan = new SessionScan(path, since, claimed);

        try
        {
            await TranscriptFiles.ReadAsync(path, scan.Read, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return scan.Facts;
    }

    private static Usage Merged(IReadOnlyList<SessionFacts> sessions, int days, DateTimeOffset until, IReadOnlyList<LoggedCall> logged)
    {
        var calls = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var (tool, count) in sessions.SelectMany(session => session.Calls))
            CollectionsMarshal.GetValueRefOrAddDefault(calls, tool, out _) += count;

        return new(
            days,
            until,
            sessions.Count(session => session.Active),
            calls,
            [.. sessions.SelectMany(session => session.Sightings)],
            sessions.SelectMany(session => session.Projects).ToHashSet(StringComparer.OrdinalIgnoreCase),
            sessions.Sum(session => session.Unreadable),
            logged);
    }
}
