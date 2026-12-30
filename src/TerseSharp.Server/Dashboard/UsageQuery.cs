using System.Collections.Immutable;

namespace TerseSharp.Server.Dashboard;

internal sealed record UsageQuery(int Days, string? Repository, string? Session, DateTimeOffset Now, TimeZoneInfo Zone)
{
    public int SecondsPerTurn { get; init; }

    private TimeAxis Axis { get; } = new(Days, Zone);

    private DateTimeOffset From => Days is 0 ? DateTimeOffset.MinValue : Now - TimeSpan.FromDays(Days);

    public UsageSnapshot Current(UsageSnapshot all) => Within(all, From, Now.AddTicks(1));

    public UsageSnapshot? Before(UsageSnapshot all) => Days > 0 && all.First is { } first && first <= From - TimeSpan.FromDays(Days)
        ? Within(all, From - TimeSpan.FromDays(Days), From)
        : null;

    public DateTimeOffset? RecordedSince(UsageSnapshot all) => all.First is { } first && first > From ? Local(first) : null;

    public DateTimeOffset Local(DateTimeOffset at) => Axis.Local(at);

    public DateTimeOffset BucketOf(DateTimeOffset at) => Axis.BucketOf(at);

    public ImmutableArray<DateTimeOffset> Buckets(UsageSnapshot current)
    {
        var starts = ImmutableArray.CreateBuilder<DateTimeOffset>();
        var last = BucketOf(Now);

        for (var start = BucketOf(Days is 0 ? current.First ?? Now : From); start <= last; start = Axis.Next(start))
            starts.Add(start);

        return starts.ToImmutable();
    }

    public bool IsPartial(DateTimeOffset start) => start < From || Axis.Next(start) > Now;

    private UsageSnapshot Within(UsageSnapshot all, DateTimeOffset from, DateTimeOffset until) => new(
        all.Version,
        [.. all.Calls.Where(entry => Selects(entry.Call, from, until) && (Session is null || string.Equals(entry.Call.Session, Session, StringComparison.Ordinal)))],
        Session is null ? [.. all.Blocks.Where(block => Selects(block, from, until))] : []);

    private bool Selects(UsageEvent entry, DateTimeOffset from, DateTimeOffset until) =>
        entry.At >= from && entry.At < until && Covers(entry.Repository);

    private bool Covers(string repository) =>
        Repository is null || string.Equals(RepositoryIdentity.Key(repository), Repository, StringComparison.Ordinal);
}
