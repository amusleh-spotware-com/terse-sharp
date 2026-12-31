using System.Text.Json;
using TerseSharp.Core;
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
    public void Prevented_CountsARefusedPartOfALandedBatch_ButNoPreview()
    {
        CallEvent[] calls =
        [
            Call(Now) with { Outcome = "CompileRegression" },
            Call(Now) with { Outcome = "CompileRegression", Preview = true },
            Call(Now) with { RefusedPart = "PolicyViolation" },
            Call(Now) with { Outcome = "AmbiguousSymbol", Preview = true },
            Call(Now) with { Outcome = "AmbiguousSymbol" },
            Call(Now) with { Outcome = "Timeout" },
            Call(Now),
        ];
        var totals = UsageReports.Overview(Snapshot(calls), Query(1)).Current;

        Assert.Equal((1, 1, 1, 3), (totals.Protection.BrokenEdits, totals.Protection.PolicyRejections, totals.Protection.RefusedGuesses, totals.Protection.Prevented));
        Assert.Equal(5, totals.Errors);
        Assert.Equal(3, UsageReports.Calls(Snapshot(calls), Query(1), new(string.Empty, UsageReports.Prevented, string.Empty, 0, 10)).Total);
    }

    [Fact]
    public void Target_OfACall_IsTheCheckoutItNames_ElseTheWorkspaceThatAnswered()
    {
        var root = Directory.CreateTempSubdirectory("terse-target").FullName;

        try
        {
            var (shop, ledger, loose) = (Path.Combine(root, "shop"), Path.Combine(root, "ledger"), Path.Combine(root, "loose"));

            Directory.CreateDirectory(Path.Combine(ledger, ".git"));

            Assert.Equal(shop, Target(new { path = "a.cs" }, shop));
            Assert.Equal(shop, Target(new { path = Path.Combine(shop, "a.cs") }, shop));
            Assert.Equal(Path.Combine(ledger, "a.cs"), Target(new { path = Path.Combine(ledger, "a.cs") }, shop));
            Assert.Equal(Path.Combine(ledger, "b.cs"), Target(new { paths = (string[])["a.cs", Path.Combine(ledger, "b.cs")] }, shop));
            Assert.Equal(Path.Combine(ledger, "c.md"), Target(new { edits = (object[])[new { path = Path.Combine(ledger, "c.md") }] }, shop));
            Assert.Equal(ledger, Target(new { root = ledger, path = "a.cs" }, shop));
            Assert.Equal(shop, Target(new { path = Path.Combine(loose, "a.log") }, shop));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string Target(object arguments, string answering) =>
        CallTarget.Directory(JsonSerializer.SerializeToElement(arguments).EnumerateObject().ToDictionary(static argument => argument.Name, static argument => argument.Value, StringComparer.Ordinal), answering);

    [Fact]
    public async Task Identity_OfALinkedWorktreeOrASubfolder_IsTheMainCheckout()
    {
        var root = PathBoundary.RealDirectory(Directory.CreateTempSubdirectory("terse-identity").FullName);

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

    [Fact]
    public async Task RepositoryAndFile_ReachedThroughALink_AreTheSameAsOnTheirRealPath()
    {
        var root = PathBoundary.RealDirectory(Directory.CreateTempSubdirectory("terse-identity").FullName);

        try
        {
            var (real, link) = (Path.Combine(root, "real"), Path.Combine(root, "link"));

            Directory.CreateDirectory(Path.Combine(real, "shop", ".git"));
            await File.WriteAllTextAsync(Path.Combine(real, "shop", "a.md"), "a", TestContext.Current.CancellationToken);
            LinkOrSkip(link, real);

            var seen = await Task.WhenAll(new[] { real, link }.Select(static folder => BuiltInRead.SeenAsync(new(Path.Combine(folder, "shop", "a.md")), partial: false, TestContext.Current.CancellationToken)));

            Assert.Equal(Path.Combine(real, "shop"), await RepositoryIdentity.FindAsync(Path.Combine(link, "shop"), TestContext.Current.CancellationToken));
            Assert.NotNull(seen[0]);
            Assert.Equal(seen[0], seen[1]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void LinkOrSkip(string link, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(link, target);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("this machine does not allow symbolic links: " + exception.Message);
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
