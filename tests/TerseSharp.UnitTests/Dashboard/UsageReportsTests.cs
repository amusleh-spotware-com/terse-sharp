using System.Text;
using System.Text.Json;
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

    [Theory]
    [InlineData("build", 90_000, 30_000L)]
    [InlineData("build", 120, 120L)]
    [InlineData("build", 0, null)]
    [InlineData("find_usages", 120, null)]
    public void Printed_CapsDotnetsOutputAtWhatTheShellWouldHaveKept(string tool, long characters, long? expected) =>
        Assert.Equal(expected, SavingsLedger.Printed(tool, characters));

    [Fact]
    public async Task Baseline_CreditsAFileOnceAndCapsIt()
    {
        var file = new FileInfo(Path.Combine(Fixtures.RepositoryRoot, "CHANGELOG.md"));
        var ledger = new SavingsLedger();
        var arguments = Arguments("paths", "[\"CHANGELOG.md\", \"./CHANGELOG.md\", \"missing.md\"]");

        Assert.True(file.Length > SavingsLedger.MaxReadCharacters);
        Assert.Equal(SavingsLedger.MaxReadCharacters, await BaselineAsync(ledger, arguments, string.Empty));
        Assert.Equal(0, await BaselineAsync(ledger, arguments, string.Empty));
        Assert.Null(await BaselineAsync(new SavingsLedger(), new(arguments) { ["ref"] = JsonElement.Parse("\"main\"") }, string.Empty));
        Assert.Null(await BaselineAsync(new SavingsLedger(), Arguments("path", "\"missing.md\""), string.Empty));
    }

    [Theory]
    [InlineData("lines")]
    [InlineData("section")]
    [InlineData(null)]
    public async Task Baseline_OfAPartialOrClippedRead_IsWhatItReturned_AndLeavesTheRest(string? partial)
    {
        var ledger = new SavingsLedger();
        var whole = Arguments("path", "\"CHANGELOG.md\"");
        var part = partial is null ? whole : new(whole) { [partial] = JsonElement.Parse("\"1-2\"") };
        var answer = new string('x', 984) + "next: startLine=";

        Assert.Equal(1_000, await BaselineAsync(ledger, part, answer));
        Assert.Equal(SavingsLedger.MaxReadCharacters - 1_000, await BaselineAsync(ledger, whole, string.Empty));
        Assert.Equal(0, await BaselineAsync(ledger, part, answer));
    }

    [Theory]
    [InlineData("README.md:3-5\nx", null)]
    [InlineData("src/TerseSharp.Core/Result.cs:3-5\npublic", "src/TerseSharp.Core/Result.cs")]
    [InlineData("M:X\nat src/TerseSharp.Core/Result.cs:3:5 in N", "src/TerseSharp.Core/Result.cs")]
    [InlineData("see src/TerseSharp.Core/Result.cs:3", null)]
    public async Task Baseline_ForASymbol_IsTheFileThatDeclaresIt(string answer, string? file)
    {
        long? expected = file is null
            ? null
            : Encoding.UTF8.GetCharCount(await File.ReadAllBytesAsync(Path.Combine(Fixtures.RepositoryRoot, file), TestContext.Current.CancellationToken));

        Assert.Equal(expected, await new SavingsLedger().BaselineAsync("get_symbol_source", new Dictionary<string, JsonElement>(), answer, Fixtures.RepositoryRoot, TestContext.Current.CancellationToken));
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

    private static Dictionary<string, JsonElement> Arguments(string name, string json) => new() { [name] = JsonElement.Parse(json) };

    private static Task<long?> BaselineAsync(SavingsLedger ledger, Dictionary<string, JsonElement> arguments, string answer) =>
        ledger.BaselineAsync("read_text", arguments, answer, Fixtures.RepositoryRoot, TestContext.Current.CancellationToken);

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
