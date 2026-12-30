using System.Collections.Immutable;
using TerseSharp.Dashboard.Contracts;

namespace TerseSharp.Server.Dashboard;

internal static class ReportParts
{
    public static ImmutableArray<TimeBucket> Timeline(UsageSnapshot current, UsageQuery query)
    {
        var calls = current.Calls.ToLookup(entry => query.BucketOf(entry.Call.At));
        var blocks = current.Blocks.ToLookup(block => query.BucketOf(block.At));

        return [.. query.Buckets(current).Select(start => Bucket(query.Placed(start), [.. calls[start]], [.. blocks[start]]))];
    }

    public static CallRow Row(IndexedCall entry, UsageQuery query)
    {
        var call = entry.Call;

        return new(entry.Id, query.Local(call.At), RepositoryIdentity.Name(call.Repository), call.Tool, call.Outcome)
        {
            Session = call.Session,
            Milliseconds = call.Milliseconds,
            InputTokens = UsageFigures.Estimated(call.InputCharacters),
            OutputTokens = UsageFigures.Estimated(call.OutputCharacters),
            SavedTokens = Saved(call),
            SavedMilliseconds = TimeFigures.Saved(call, query.SecondsPerTurn),
            Rejected = Counted(call, FindingVerdict.Rejected),
            Warned = Counted(call, FindingVerdict.Warned),
        };
    }

    public static IEnumerable<FindingRow> Findings(IndexedCall entry, UsageQuery query) => entry.Call.Findings.Select(finding =>
    {
        var rule = RuleCatalog.Identified(finding.Id);

        return new FindingRow(entry.Id, query.Local(entry.Call.At), RepositoryIdentity.Name(entry.Call.Repository), entry.Call.Tool, finding)
        {
            Key = rule.Key,
            Security = rule.Security,
        };
    });

    public static ImmutableArray<RepositoryRow> Repositories(UsageSnapshot current, UsageQuery query)
    {
        var calls = current.Calls.ToLookup(static entry => RepositoryIdentity.Key(entry.Call.Repository));
        var blocks = current.Blocks.ToLookup(static block => RepositoryIdentity.Key(block.Repository));

        return
        [
            .. calls.Select(static group => group.Key)
                .Union(blocks.Select(static group => group.Key), StringComparer.Ordinal)
                .Select(key => Repository(key, [.. calls[key]], [.. blocks[key]], query))
                .OrderByDescending(static row => row.Last),
        ];
    }

    public static ImmutableArray<NamedCount> Counted(IEnumerable<string> names) =>
        [.. names.CountBy(static name => name).Select(static pair => new NamedCount(pair.Key, pair.Value)).OrderByDescending(static row => row.Count).ThenBy(static row => row.Name, StringComparer.Ordinal)];

    private static RepositoryRow Repository(string key, ImmutableArray<IndexedCall> calls, ImmutableArray<BlockEvent> blocks, UsageQuery query)
    {
        var latest = calls.Select(static entry => (UsageEvent)entry.Call).Concat(blocks).MaxBy(static entry => entry.At);
        var path = latest?.Repository ?? string.Empty;

        return new(key, RepositoryIdentity.Name(path), path, query.Local(latest?.At ?? query.Now), UsageFigures.Totals(calls, blocks))
        {
            Exists = Directory.Exists(path),
        };
    }

    private static TimeBucket Bucket(DateTimeOffset start, ImmutableArray<IndexedCall> calls, ImmutableArray<BlockEvent> blocks) =>
        new(start, calls.Length, calls.Count(static entry => UsageFigures.Failed(entry.Call)), UsageFigures.Tokens(calls), UsageFigures.Protection(calls, blocks));

    private static long? Saved(CallEvent call) => call.BaselineCharacters is { } baseline
        ? UsageFigures.Estimated(baseline) - UsageFigures.Estimated(call.OutputCharacters)
        : null;

    private static int Counted(CallEvent call, FindingVerdict verdict) =>
        call.Findings.Where(finding => finding.Verdict == verdict).Sum(static finding => finding.Count);
}
