using System.Collections.Frozen;
using System.Collections.Immutable;
using TerseSharp.Dashboard.Contracts;

namespace TerseSharp.Server.Dashboard;

internal sealed record CallFilter(string Tool, string Outcome, string Text, int Skip, int Take)
{
    public bool Names(string tool) => Tool.Length is 0 || string.Equals(tool, Tool, StringComparison.Ordinal);

    public bool Mentions(CallEvent call) =>
        new[] { call.Tool, call.Outcome, call.Repository }.Any(part => part.Contains(Text, StringComparison.OrdinalIgnoreCase));
}

internal static class UsageReports
{
    public const string Errors = "errors";
    public const string Prevented = "prevented";
    public const string Policy = "policy";

    private const int LatestCalls = 7;
    private const int LatestFindings = 200;
    private const int HoursPerDay = 24;

    public static OverviewReport Overview(UsageSnapshot all, UsageQuery query)
    {
        var current = query.Current(all);

        return new(
            UsageFigures.Totals(current.Calls, current.Blocks),
            query.Before(all) is { } before ? UsageFigures.Totals(before.Calls, before.Blocks) : null,
            ReportParts.Timeline(current, query),
            Tools(current))
        {
            Hours = Hours(current, query),
            Latest = [.. current.Calls.Reverse().Take(LatestCalls).Select(entry => ReportParts.Row(entry, query))],
            Repositories = ReportParts.Repositories(current, query),
            Time = TimeFigures.Report(current, query.SecondsPerTurn),
        };
    }

    public static CallPage Calls(UsageSnapshot all, UsageQuery query, CallFilter filter)
    {
        var current = query.Current(all);
        IndexedCall[] matched = [.. current.Calls.Where(entry => Matches(entry.Call, filter)).Reverse()];

        return new(
            matched.Length,
            [.. matched.Skip(filter.Skip).Take(filter.Take).Select(entry => ReportParts.Row(entry, query))],
            [.. current.Calls.Select(static entry => entry.Call.Tool).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]);
    }

    public static CallDetail Detail(IndexedCall entry, CallEvent whole, UsageQuery query) => new(
        ReportParts.Row(entry, query),
        whole.Arguments,
        whole.Answer,
        [.. ReportParts.Findings(entry, query)])
    {
        Client = whole.Client,
        Version = whole.Version,
        Clipped = whole.Arguments.Length < whole.InputCharacters || whole.Answer.Length < whole.OutputCharacters,
        BaselineTokens = CallTokens.Baseline(whole),
        Time = TimeFigures.One(whole, query.SecondsPerTurn),
    };

    public static SessionList Sessions(UsageSnapshot all, UsageQuery query, FrozenSet<string> live) => new(
    [
        .. query.Current(all).Calls
            .GroupBy(static entry => entry.Call.Session, StringComparer.Ordinal)
            .Select(group => Session(group.Key, [.. group], query, live.Contains(group.Key)))
            .OrderByDescending(static row => row.Last),
    ]);

    public static ProtectionReport Protection(UsageSnapshot all, UsageQuery query)
    {
        var current = query.Current(all);
        FindingRow[] findings = [.. current.Calls.Reverse().SelectMany(entry => ReportParts.Findings(entry, query))];

        return new(
            UsageFigures.Totals(current.Calls, current.Blocks),
            ReportParts.Timeline(current, query),
            [.. PolicyRulesInUse.Seen(findings)],
            [.. findings.Take(LatestFindings), .. findings.Skip(LatestFindings).Where(static row => row.Security).Take(LatestFindings)])
        {
            Replacements = ReportParts.Counted(current.Blocks.Select(static block => block.Replacement)),
            Blocks = [.. current.Blocks.Reverse().Take(LatestFindings).Select(block => new BlockRow(query.Local(block.At), RepositoryIdentity.Name(block.Repository), block.Tool, block.Replacement, block.Text))],
            Refusals = ReportParts.Counted(current.Calls.Select(static entry => entry.Call).Where(UsageFigures.Failed).Select(static call => call.Outcome)),
        };
    }

    private static SessionRow Session(string id, ImmutableArray<IndexedCall> calls, UsageQuery query, bool live) =>
        new(id, calls[^1].Call.Client, calls[^1].Call.Version, query.Local(calls[0].Call.At), query.Local(calls[^1].Call.At))
        {
            Live = live,
            Repositories = [.. calls.Select(static entry => entry.Call.Repository).DistinctBy(RepositoryIdentity.Key, StringComparer.Ordinal).Select(RepositoryIdentity.Name)],
            Totals = UsageFigures.Totals(calls, []),
            SurfaceTokens = calls.Max(static entry => entry.Call.SurfaceTokens),
        };

    private static ImmutableArray<ToolUsage> Tools(UsageSnapshot current) =>
    [
        .. current.Calls
            .GroupBy(static entry => entry.Call.Tool, StringComparer.Ordinal)
            .Select(static group => new ToolUsage(group.Key, group.Count(), group.Count(static entry => UsageFigures.Failed(entry.Call)), UsageFigures.Tokens(group), UsageFigures.Speed(group)))
            .OrderByDescending(static row => row.Calls)
            .ThenBy(static row => row.Tool, StringComparer.Ordinal),
    ];

    private static ImmutableArray<HourLoad> Hours(UsageSnapshot current, UsageQuery query)
    {
        var loads = current.Calls.CountBy(entry => (query.Local(entry.Call.At).DayOfWeek, query.Local(entry.Call.At).Hour)).ToDictionary();

        return
        [
            .. Enum.GetValues<DayOfWeek>().SelectMany(static _ => Enumerable.Range(0, HoursPerDay), (day, hour) => new HourLoad(day, hour, loads.GetValueOrDefault((day, hour)))),
        ];
    }

    private static bool Matches(CallEvent call, CallFilter filter) =>
        filter.Names(call.Tool) && Resulted(call, filter.Outcome) && filter.Mentions(call);

    private static bool Resulted(CallEvent call, string outcome) => outcome switch
    {
        Errors => UsageFigures.Failed(call),
        Prevented => call.Outcome is nameof(TerseErrorCode.CompileRegression) or nameof(TerseErrorCode.PolicyViolation) || UsageFigures.Refused(call.Outcome),
        Policy => !call.Findings.IsEmpty,
        _ => true,
    };
}
