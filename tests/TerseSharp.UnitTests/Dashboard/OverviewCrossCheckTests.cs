using TerseSharp.Dashboard.Contracts;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.UnitTests.Dashboard;

public sealed class OverviewCrossCheckTests : IAsyncLifetime
{
    private const int SecondsPerTurn = 7;
    private const int Page = 170;

    private readonly string home = Path.Combine(Path.GetTempPath(), "terse-cross-check", Guid.NewGuid().ToString("N"));

    private RawUsage raw = new([]);
    private UsageSnapshot all = UsageSnapshot.Empty;

    public static TheoryData<int> Periods => [1, 7, 30, 90, 0];

    public async ValueTask InitializeAsync()
    {
        using var index = new UsageIndex(home);

        raw = new(RawLedger.Settled(await new GeneratedUsage(home).WrittenAsync(TestContext.Current.CancellationToken)));
        all = await index.RefreshedAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        Directory.Delete(home, recursive: true);

        return ValueTask.CompletedTask;
    }

    [Theory]
    [MemberData(nameof(Periods))]
    public void EveryTile_IsWhatAnIndependentSumOfTheStoredLinesGives(int days)
    {
        var stored = Stored(days);
        var report = UsageReports.Overview(all, Query(days));

        Assert.Equal(0, all.Unreadable);
        Assert.True(stored.Calls.Length > 40);
        AssertTotals(stored, report.Current);
        Assert.Equal(new TimeSaved(stored.Runs, stored.RunMilliseconds, stored.RoundTrips, SecondsPerTurn), report.Time.Total);
        Assert.Equal(stored.RunMilliseconds + (1_000L * SecondsPerTurn * stored.RoundTrips), report.Time.Total.Milliseconds);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    public void PeriodBefore_IsTheSameSumOverTheDaysJustBefore(int days)
    {
        var from = GeneratedUsage.Now.AddDays(-days);
        var before = Assert.IsType<Totals>(UsageReports.Overview(all, Query(days)).Previous);

        AssertTotals(raw.Within(from.AddDays(-days), from.AddTicks(-1)), before);
    }

    [Theory]
    [MemberData(nameof(Periods))]
    public void EveryTableOfTheOverview_AddsUpToItsTile(int days)
    {
        var report = UsageReports.Overview(all, Query(days));
        var total = report.Current;

        AssertParts(total, [.. report.Timeline.Select(static bucket => (bucket.Calls, bucket.Errors, bucket.Tokens))]);
        AssertParts(total, [.. report.Tools.Select(static tool => (tool.Calls, tool.Errors, tool.Tokens))]);
        AssertParts(total, [.. report.Repositories.Select(static row => (row.Totals.Calls, row.Totals.Errors, row.Totals.Tokens))]);
        Assert.Equal(total.Protection, Added(report.Timeline.Select(static bucket => bucket.Protection)));
        Assert.Equal(total.Protection, Added(report.Repositories.Select(static row => row.Totals.Protection)));
        Assert.Equal(total.Calls, report.Hours.Sum(static load => load.Calls));
        Assert.Equal(total.Repositories, report.Repositories.Length);
        Assert.Equal(report.Time.Total.Milliseconds, report.Time.Tools.Sum(static row => row.Saved.Milliseconds));
        Assert.Equal(report.Time.Total.RoundTrips, report.Time.Tools.Sum(static row => row.Saved.RoundTrips));
    }

    [Theory]
    [MemberData(nameof(Periods))]
    public void EveryBucketAndHour_HoldsTheCallsOfItsLocalTime(int days)
    {
        var report = UsageReports.Overview(all, Query(days));
        DateTimeOffset[] times = [.. Stored(days).Calls.Select(static call => TimeZoneInfo.ConvertTime(call.GetProperty("at").GetDateTimeOffset(), BerlinTime.Zone))];

        Assert.All(report.Hours, load => Assert.Equal(times.Count(at => at.DayOfWeek == load.Day && at.Hour == load.Hour), load.Calls));
        Assert.All(report.Timeline.Zip(report.Timeline.Skip(1)), pair => Assert.Equal(times.Count(at => at >= pair.First.Start && at < pair.Second.Start), pair.First.Calls));
        Assert.Equal(times.Count(at => at >= report.Timeline[^1].Start), report.Timeline[^1].Calls);
    }

    [Theory]
    [MemberData(nameof(Periods))]
    public void Protection_AddsUpByReasonByReplacementAndByRule(int days)
    {
        var stored = Stored(days);
        var report = UsageReports.Protection(all, Query(days));

        AssertTotals(stored, report.Current);
        Assert.Equal(stored.Errors, report.Refusals.Sum(static row => row.Count));
        Assert.Equal(stored.Blocks.Length, report.Replacements.Sum(static row => row.Count));
        Assert.Equal(stored.AllFindings, report.Rules.Sum(static rule => rule.Hits));
        Assert.Equal(stored.Warnings, report.Rules.Sum(static rule => rule.Warned));
        Assert.Equal(stored.SecurityFindings, report.Rules.Where(static rule => rule.Security).Sum(static rule => rule.Rejected + rule.Warned));
    }

    [Theory]
    [MemberData(nameof(Periods))]
    public void EveryFilter_SplitsTheTotalWithoutALossOrATwin(int days)
    {
        var query = Query(days);
        var total = UsageReports.Overview(all, query).Current;
        var sessions = UsageReports.Sessions(all, query, []).Rows;
        var repositories = ReportParts.Repositories(query.Current(all), query);
        var page = UsageReports.Calls(all, query, Everything);

        AssertParts(total, [.. sessions.Select(static row => (row.Totals.Calls, row.Totals.Errors, row.Totals.Tokens))]);
        AssertParts(total, [.. repositories.Select(row => UsageReports.Overview(all, query with { Repository = row.Key }).Current).Select(static part => (part.Calls, part.Errors, part.Tokens))]);
        Assert.Equal(total.Calls, page.Tools.Sum(tool => UsageReports.Calls(all, query, Everything with { Tool = tool }).Total));
        Assert.Equal(total.Errors, UsageReports.Calls(all, query, Everything with { Outcome = UsageReports.Errors }).Total);
        Assert.Equal(total.Protection.Prevented - total.Protection.BlockedTools, UsageReports.Calls(all, query, Everything with { Outcome = UsageReports.Prevented }).Total);
        Assert.All(sessions, row => Assert.Equal(row.Totals.Calls, UsageReports.Calls(all, query with { Session = row.Id }, Everything).Total));
    }

    [Fact]
    public void CallList_PagedToItsEnd_HoldsEveryCallOnceAndAddsUpToTheTiles()
    {
        var query = Query(30);
        var total = UsageReports.Overview(all, query);
        CallRow[] rows = [.. Enumerable.Range(0, (total.Current.Calls / Page) + 1).SelectMany(page => UsageReports.Calls(all, query, Everything with { Skip = page * Page, Take = Page }).Rows)];

        Assert.Equal(total.Current.Calls, rows.Select(static row => row.Id).Distinct().Count());
        Assert.Equal(total.Current.Tokens.Input, rows.Sum(static row => row.InputTokens));
        Assert.Equal(total.Current.Tokens.Output, rows.Sum(static row => row.OutputTokens));
        Assert.Equal(total.Current.Tokens.Saved, rows.Sum(static row => row.SavedTokens ?? 0));
        Assert.Equal(total.Time.Total.Milliseconds, rows.Sum(static row => row.SavedMilliseconds ?? 0));
        Assert.Equal(total.Current.Protection.PolicyWarnings, rows.Sum(static row => row.Warned));
    }

    [Fact]
    public void GeneratedCalls_HoldEveryWayAReadIsSettled()
    {
        CallEvent[] reads = [.. all.Calls.Select(static entry => entry.Call).Where(static call => !call.Files.IsEmpty)];

        Assert.True(raw.Unattributed > 40);
        Assert.Contains(reads, static call => call is { BaselineTokens: 0, RoundTrips: -1 });
        Assert.Contains(reads, static call => call is { BaselineTokens: > 0, RoundTrips: > 0 });
        Assert.Contains(reads, static call => call is { Partial: false, BaselineTokens: > 0 } && call.Files.Any(static file => file.Clipped) && call.Files.Any(static file => !file.Clipped));
    }

    private static CallFilter Everything { get; } = new(string.Empty, string.Empty, string.Empty, 0, 0);

    private static UsageQuery Query(int days) => new(days, null, null, GeneratedUsage.Now, BerlinTime.Zone) { SecondsPerTurn = SecondsPerTurn };

    private RawUsage Stored(int days) => raw.Within(days is 0 ? DateTimeOffset.MinValue : GeneratedUsage.Now.AddDays(-days), GeneratedUsage.Now);

    private static void AssertTotals(RawUsage stored, Totals totals)
    {
        Assert.Equal((stored.Calls.Length, stored.Errors, stored.MeasuredCalls), (totals.Calls, totals.Errors, totals.MeasuredCalls));
        Assert.Equal(new TokenFlow(stored.Input, stored.Output, stored.Baseline, stored.Measured), totals.Tokens);
        Assert.Equal(stored.Unattributed, totals.UnattributedCalls);
        Assert.Equal((stored.Sessions, stored.Repositories), (totals.Sessions, totals.Repositories));
        Assert.Equal(new Speed(stored.Within(0.5), stored.Within(0.95)), totals.Speed);
        Assert.Equal(new Protection(stored.Broken, stored.RejectedEdits, stored.Warnings, stored.SecurityFindings, stored.Blocks.Length) { RefusedGuesses = stored.Unsafe }, totals.Protection);
        Assert.Equal(stored.Broken + stored.RejectedEdits + stored.Blocks.Length + stored.Unsafe, totals.Protection.Prevented);
    }

    private static void AssertParts(Totals total, (int Calls, int Errors, TokenFlow Tokens)[] parts)
    {
        Assert.Equal((total.Calls, total.Errors), (parts.Sum(static part => part.Calls), parts.Sum(static part => part.Errors)));
        Assert.Equal(total.Tokens, new(parts.Sum(static part => part.Tokens.Input), parts.Sum(static part => part.Tokens.Output), parts.Sum(static part => part.Tokens.Baseline), parts.Sum(static part => part.Tokens.Measured)));
    }

    private static Protection Added(IEnumerable<Protection> parts) => parts.Aggregate(Protection.None, static (sum, part) =>
        new(sum.BrokenEdits + part.BrokenEdits, sum.PolicyRejections + part.PolicyRejections, sum.PolicyWarnings + part.PolicyWarnings, sum.SecurityFindings + part.SecurityFindings, sum.BlockedTools + part.BlockedTools)
        {
            RefusedGuesses = sum.RefusedGuesses + part.RefusedGuesses,
        });
}
