using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class ServerRecordsTests : IDisposable
{
    private static readonly DateTime Started = new(2026, 12, 24, 9, 0, 0, DateTimeKind.Utc);

    private readonly DirectoryInfo home = Directory.CreateTempSubdirectory("terse-records-");

    public void Dispose() => home.Delete(recursive: true);

    [Theory]
    [InlineData(5000L, 5000L, 120, true)]
    [InlineData(5000L, 7000L, 0, false)]
    [InlineData(null, 7000L, 120, false)]
    [InlineData(null, 7000L, 0, true)]
    [InlineData(5000L, null, 120, false)]
    public void SameProcess_ComparesStartTicksWhereBothAreKnownAndTheClockOnlyOtherwise(long? recorded, long? now, int clockMovedMinutes, bool same) =>
        Assert.Equal(same, ServerRecords.SameProcess(new(1, Started, string.Empty, string.Empty, recorded), now, Started.AddMinutes(clockMovedMinutes)));

    [Theory]
    [InlineData("4242 (terse) S 1 4242 4242 0 -1 4194304 100 0 0 0 5 2 0 0 20 0 30 0 987654 1000 50", 987654L)]
    [InlineData("4242 (my (odd) app) S 1 4242 4242 0 -1 4194304 100 0 0 0 5 2 0 0 20 0 30 0 987654 1000 50\n", 987654L)]
    [InlineData("4242 (terse) S 1", null)]
    [InlineData("", null)]
    public void Parse_ForAProcStatLine_ReadsTheStartTicksPastAnyProcessName(string stat, long? ticks) =>
        Assert.Equal(ticks, ProcessTicks.Parse(stat));

    [Fact]
    public async Task Live_ForAServerWhoseClockMovedAnHourSinceItStarted_KeepsItWhereStartTicksExist()
    {
        var started = ServerPresence.Current() with { StartedUtc = ServerPresence.Current().StartedUtc.AddHours(-1) };

        await ServerRecords.WriteAsync(home.FullName, await ServerRecords.StampedAsync(started, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

        Assert.Equal(OperatingSystem.IsLinux() ? 1 : 0, (await ServerRecords.ReadAllAsync(home.FullName, TestContext.Current.CancellationToken)).Live.Count);
    }
}
