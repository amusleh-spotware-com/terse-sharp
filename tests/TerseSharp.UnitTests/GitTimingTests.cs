using TerseSharp.Core;
using TerseSharp.Server;
using TerseSharp.Server.Tools;

namespace TerseSharp.UnitTests;

public sealed class GitTimingTests
{
    private const string Listing = "1 files\na.md  +1 -0  M";

    [Fact]
    public void Appended_OverTheThreshold_AddsOneLineNamingEveryPhaseInWholeMilliseconds()
    {
        var timing = new GitTools.GitTiming(TimeSpan.FromMilliseconds(1200), new GitTools.GitWait(TimeSpan.FromMilliseconds(800.4), TimeSpan.FromMilliseconds(650)), TimeSpan.FromMilliseconds(3000.7), TimeSpan.FromMilliseconds(4500), TimeSpan.FromMilliseconds(2400));

        var text = timing.Appended(Listing, TimeSpan.FromSeconds(10));

        Assert.Equal(Listing + "\ntiming stamp=1200 probe=800 queue=650 numstat=3000 name-status=4500 ls-files=2400", text);
    }

    [Fact]
    public void Appended_AtExactlyTheThreshold_ReturnsTheResponseUntouched()
    {
        var timing = new GitTools.GitTiming(TimeSpan.Zero, new GitTools.GitWait(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30)), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(2));

        Assert.Equal(TimeSpan.FromSeconds(10), timing.Total);
        Assert.Same(Listing, timing.Appended(Listing, TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void Appended_ForTheDefaultTimingAFailedListingCarries_NeverAddsALineEvenAtAZeroThreshold() =>
        Assert.Same(Listing, default(GitTools.GitTiming).Appended(Listing, TimeSpan.Zero));

    [Fact]
    public void Timed_ForPhasesThatNeverRanGit_ReportsZeroForEachOfThemAndTheProbesOwnTime()
    {
        var probe = new GitRead(Result.Ok(string.Empty), TimeSpan.FromMilliseconds(3), TimeSpan.FromMilliseconds(12));

        var text = GitTools.Timed(probe, GitTools.Skipped, GitTools.Skipped, GitTools.Skipped).Appended(Listing, TimeSpan.Zero);

        Assert.Equal(Listing + "\ntiming stamp=0 probe=12 queue=3 numstat=0 name-status=0 ls-files=0", text);
    }

    [Fact]
    public void Timed_ForPhasesThatRanGit_ReportsEachReadsOwnTimeAndTheQueueOfAllOfThem()
    {
        var probe = new GitRead(Result.Ok(string.Empty), TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(10));
        var numstat = new GitRead(Result.Ok(string.Empty), TimeSpan.FromMilliseconds(2), TimeSpan.FromMilliseconds(20));
        var status = new GitRead(Result.Ok(string.Empty), TimeSpan.FromMilliseconds(4), TimeSpan.FromMilliseconds(30));
        var untracked = new GitRead(Result.Ok(string.Empty), TimeSpan.FromMilliseconds(8), TimeSpan.FromMilliseconds(40));

        var text = GitTools.Timed(probe, numstat, status, untracked).Appended(Listing, TimeSpan.Zero);

        Assert.Equal(Listing + "\ntiming stamp=0 probe=10 queue=15 numstat=20 name-status=30 ls-files=40", text);
    }
}
