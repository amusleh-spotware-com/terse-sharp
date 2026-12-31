using TerseSharp.Dashboard.Contracts;

namespace TerseSharp.Server.Dashboard;

internal static class EventStorage
{
    private const long BytesPerMegabyte = 1024 * 1024;
    private const int AgentPeriods = 2;
    private const int AgentShare = 8;

    private static readonly string AgentKey = RepositoryIdentity.Key(AgentEvent.Shared);

    private static readonly EnumerationOptions Whole = new() { RecurseSubdirectories = true, IgnoreInaccessible = true };

    public static FileInfo[] Files(string home)
    {
        var root = new DirectoryInfo(DashboardFolder.Events(home));

        return root.Exists ? [.. root.EnumerateFiles(EventLog.Pattern, Whole)] : [];
    }

    public static StorageUse Measured(string home, UsageSnapshot held, TimeProvider clock)
    {
        var files = Files(home);

        return new(
            DashboardFolder.Root(home),
            files.Length,
            files.Sum(static file => file.Length),
            held.First is { } first ? TimeZoneInfo.ConvertTime(first, clock.LocalTimeZone) : null)
        {
            Unreadable = held.Unreadable,
            Ahead = held.After(clock.GetUtcNow()),
        };
    }

    public static ClearResult Limited(string home, DashboardSettings settings, DateTimeOffset now) =>
        Deleted(Excess([.. Files(home).OrderByDescending(static file => file.LastWriteTimeUtc)], settings, now));

    public static async Task<ClearResult> ClearedAsync(string home, string? key, CancellationToken cancellationToken)
    {
        var result = Deleted(Files(home).Where(file => key is null || string.Equals(file.Directory?.Name, key, StringComparison.Ordinal)));

        if (result.Deleted > 0)
            await AtomicWrite.TextAsync(DashboardFolder.Cleared(home), Guid.NewGuid().ToString(), workspaceDocument: false, cancellationToken).ConfigureAwait(false);

        return result;
    }

    private static bool NamesAgents(FileInfo file) => string.Equals(file.Directory?.Name, AgentKey, StringComparison.Ordinal);

    private static IEnumerable<FileInfo> Excess(FileInfo[] newestFirst, DashboardSettings settings, DateTimeOffset now)
    {
        var files = newestFirst.ToLookup(NamesAgents);
        var size = settings.Megabytes * BytesPerMegabyte;
        var share = Math.Min(size / AgentShare, files[true].Sum(static file => file.Length));

        return Excess(files[false], size - share, now.UtcDateTime.AddDays(-settings.Days)).Concat(Excess(files[true], share, now.UtcDateTime.AddDays(-settings.Days * AgentPeriods)));
    }

    private static IEnumerable<FileInfo> Excess(IEnumerable<FileInfo> newestFirst, long size, DateTime oldest)
    {
        var room = size;

        foreach (var (index, file) in newestFirst.Index())
        {
            room -= file.Length;

            if (file.LastWriteTimeUtc < oldest || (index > 0 && room < 0))
                yield return file;
        }
    }

    private static ClearResult Deleted(IEnumerable<FileInfo> files)
    {
        var outcomes = files.Select(Gone).CountBy(static gone => gone).ToDictionary();

        return new(outcomes.GetValueOrDefault(true), outcomes.GetValueOrDefault(false));
    }

    private static bool Gone(FileInfo file)
    {
        try
        {
            file.Delete();

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
