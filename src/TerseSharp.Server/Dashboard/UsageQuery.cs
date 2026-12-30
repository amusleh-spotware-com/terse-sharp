using System.Collections.Immutable;

namespace TerseSharp.Server.Dashboard;

internal sealed record UsageQuery(int Days, string? Repository, string? Session, DateTimeOffset Now, TimeZoneInfo Zone)
{
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    public int SecondsPerTurn { get; init; }

    private DateTimeOffset From => Days is 0 ? DateTimeOffset.MinValue : Now - TimeSpan.FromDays(Days);

    private TimeSpan Width => Days switch
    {
        1 => Hour,
        > 1 and <= 7 => Hour * 6,
        _ => TimeSpan.FromDays(1),
    };

    public UsageSnapshot Current(UsageSnapshot all) => Within(all, From, DateTimeOffset.MaxValue);

    public UsageSnapshot Previous(UsageSnapshot all) => Days is 0 ? UsageSnapshot.Empty : Within(all, From - TimeSpan.FromDays(Days), From);

    public DateTimeOffset Local(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, Zone);

    public DateTimeOffset Placed(DateTime wall) => new(wall, Zone.GetUtcOffset(wall));

    public DateTime BucketOf(DateTimeOffset at)
    {
        var wall = Local(at).DateTime;

        return wall - TimeSpan.FromTicks(wall.TimeOfDay.Ticks % Width.Ticks);
    }

    public ImmutableArray<DateTime> Buckets(UsageSnapshot current)
    {
        var starts = ImmutableArray.CreateBuilder<DateTime>();
        var last = BucketOf(Now);

        for (var start = BucketOf(Days is 0 ? Earliest(current) : From); start <= last; start += Width)
            starts.Add(start);

        return starts.ToImmutable();
    }

    private DateTimeOffset Earliest(UsageSnapshot current) =>
        current.Calls.Take(1).Select(static entry => entry.Call.At)
            .Concat(current.Blocks.Take(1).Select(static block => block.At))
            .DefaultIfEmpty(Now)
            .Min();

    private UsageSnapshot Within(UsageSnapshot all, DateTimeOffset from, DateTimeOffset until) => new(
        all.Version,
        [.. all.Calls.Where(entry => Selects(entry.Call, from, until) && (Session is null || string.Equals(entry.Call.Session, Session, StringComparison.Ordinal)))],
        Session is null ? [.. all.Blocks.Where(block => Selects(block, from, until))] : []);

    private bool Selects(UsageEvent entry, DateTimeOffset from, DateTimeOffset until) =>
        entry.At >= from && entry.At < until && Covers(entry.Repository);

    private bool Covers(string repository) =>
        Repository is null || string.Equals(RepositoryIdentity.Key(repository), Repository, StringComparison.Ordinal);
}
