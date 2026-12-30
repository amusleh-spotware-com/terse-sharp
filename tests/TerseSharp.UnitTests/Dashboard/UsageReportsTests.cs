using TerseSharp.Dashboard.Contracts;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.UnitTests.Dashboard;

public sealed class UsageReportsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 10, 30, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo Ahead = TimeZoneInfo.CreateCustomTimeZone("ahead", TimeSpan.FromHours(3), "ahead", "ahead");

    [Theory]
    [InlineData(1, 25, 1)]
    [InlineData(7, 29, 6)]
    [InlineData(30, 31, 24)]
    public void Buckets_CoverThePeriodWithoutAGap(int days, int count, int hours)
    {
        var buckets = Query(days).Buckets(UsageSnapshot.Empty);

        Assert.Equal(count, buckets.Length);
        Assert.All(buckets.Skip(1).Zip(buckets), pair => Assert.Equal(TimeSpan.FromHours(hours), pair.First - pair.Second));
        Assert.Contains(Query(days).BucketOf(Now), buckets);
    }

    [Fact]
    public void Overview_PlacesACallInItsLocalHourAndDay()
    {
        var report = UsageReports.Overview(Snapshot(Call(new(2026, 12, 29, 22, 15, 0, TimeSpan.Zero))), Query(7));

        Assert.Equal(new HourLoad(DayOfWeek.Wednesday, 1, 1), Assert.Single(report.Hours, static load => load.Calls > 0));
        Assert.Equal(new DateTimeOffset(2026, 12, 30, 0, 0, 0, TimeSpan.FromHours(3)), Assert.Single(report.Timeline, static bucket => bucket.Calls > 0).Start);
        Assert.Equal(24 * 7, report.Hours.Length);
    }

    [Fact]
    public void Totals_SubtractOnlyMeasuredAnswers_AndKeepALossVisible()
    {
        var totals = UsageReports.Overview(Snapshot(
            Call(Now) with { OutputCharacters = 400, BaselineCharacters = 0 },
            Call(Now) with { OutputCharacters = 40_000 }), Query(1)).Current;

        Assert.Equal(-100, totals.Tokens.Saved);
        Assert.Equal(10_100, totals.Tokens.Output);
        Assert.Equal(1, totals.MeasuredCalls);
    }

    [Fact]
    public void Totals_TakeTheRecordedTokens_AndFourCharactersForAnOlderEvent()
    {
        var totals = UsageReports.Overview(Snapshot(
            Call(Now) with { InputCharacters = 400, InputTokens = 130, OutputCharacters = 800, OutputTokens = 190, BaselineCharacters = 4_000, BaselineTokens = 900 },
            Call(Now) with { InputCharacters = 401, OutputCharacters = 800, BaselineCharacters = 4_000 }), Query(1)).Current;

        Assert.Equal(new TokenFlow(130 + 101, 190 + 200, 900 + 1_000, 190 + 200), totals.Tokens);
    }

    [Fact]
    public async Task Identity_OfALinkedWorktreeOrASubfolder_IsTheMainCheckout()
    {
        var root = Directory.CreateTempSubdirectory("terse-identity").FullName;

        try
        {
            var main = Directory.CreateDirectory(Path.Combine(root, "main"));
            var own = main.CreateSubdirectory(".git").CreateSubdirectory("worktrees").CreateSubdirectory("side");
            var side = Directory.CreateDirectory(Path.Combine(root, "side"));

            await File.WriteAllTextAsync(Path.Combine(side.FullName, ".git"), "gitdir: " + own.FullName, TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(own.FullName, "commondir"), "../..", TestContext.Current.CancellationToken);

            Assert.Equal(main.FullName, await RepositoryIdentity.FindAsync(side.CreateSubdirectory("src").FullName, TestContext.Current.CancellationToken));
            Assert.Equal(main.FullName, await RepositoryIdentity.FindAsync(main.FullName, TestContext.Current.CancellationToken));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static UsageQuery Query(int days) => new(days, null, null, Now, Ahead);

    private static UsageSnapshot Snapshot(params CallEvent[] calls) => new(1, [.. calls.Select(static (call, index) => new IndexedCall(index, call, default))], []);

    private static CallEvent Call(DateTimeOffset at) => new(at, "/work/shop", "s", "read_text", "ok")
    {
        Client = "c",
        Version = "1",
        Milliseconds = 1,
        InputCharacters = 4,
        OutputCharacters = 4,
    };
}
