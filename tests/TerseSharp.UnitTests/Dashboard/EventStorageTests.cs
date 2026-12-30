using TerseSharp.Dashboard.Contracts;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.UnitTests.Dashboard;

public sealed class EventStorageTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);
    private static readonly DashboardSettings Settings = new(true, 30, 1, 100);

    private readonly string home = Path.Combine(Path.GetTempPath(), "terse-dashboard-unit", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(home))
            Directory.Delete(home, recursive: true);
    }

    [Fact]
    public async Task Limited_DropsWhatIsTooOldAndThenTheOldestPastTheSize_ButNeverTheNewest()
    {
        await StoredAsync("old", days: 31, kilobytes: 1);
        await StoredAsync("third", days: 3, kilobytes: 300);
        await StoredAsync("second", days: 2, kilobytes: 600);
        await StoredAsync("first", days: 1, kilobytes: 300);

        Assert.Equal(new ClearResult(2, 0), EventStorage.Limited(home, Settings, Now));
        Assert.Equal(["first.jsonl", "second.jsonl"], EventStorage.Files(home).Select(static file => file.Name).Order(StringComparer.Ordinal));

        await StoredAsync("huge", days: 0, kilobytes: 5_000);
        EventStorage.Limited(home, Settings, Now);
        Assert.Equal(["huge.jsonl"], EventStorage.Files(home).Select(static file => file.Name));
    }

    [Fact]
    public async Task AppendAsync_FromManyWritersOfOneFile_LosesAndTearsNothing()
    {
        var block = new BlockEvent(Now, home, "s", "Bash", "build") { Text = "line\nbreak \u00e9" };

        Assert.All(await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => EventLog.AppendAsync(home, block, EventLog.BlockWriter, TestContext.Current.CancellationToken))), Assert.True);

        using var index = new UsageIndex(home);
        var blocks = (await index.RefreshedAsync(TestContext.Current.CancellationToken)).Blocks;

        Assert.Equal(20, blocks.Length);
        Assert.All(blocks, stored => Assert.Equal(block, stored));
        Assert.Single(EventStorage.Files(home));
    }

    [Fact]
    public async Task Index_ReadsOnlyWholeLines_SkipsBrokenOnes_AndForgetsDeletedFiles()
    {
        await EventLog.AppendAsync(home, new BlockEvent(Now, home, "s", "Bash", "build"), "1", TestContext.Current.CancellationToken);

        var path = Assert.Single(EventStorage.Files(home)).FullName;
        var whole = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

        using var index = new UsageIndex(home);

        await File.AppendAllTextAsync(path, "not json\n{\"kind\":\"later\"}\n" + whole[..20], TestContext.Current.CancellationToken);
        Assert.Single((await index.RefreshedAsync(TestContext.Current.CancellationToken)).Blocks);
        await File.AppendAllTextAsync(path, whole[20..], TestContext.Current.CancellationToken);

        var second = await index.RefreshedAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, second.Blocks.Length);
        Assert.Equal(second.Version, (await index.RefreshedAsync(TestContext.Current.CancellationToken)).Version);
        await EventStorage.ClearedAsync(home, key: null, TestContext.Current.CancellationToken);

        var cleared = await index.RefreshedAsync(TestContext.Current.CancellationToken);

        Assert.Empty(cleared.Blocks);
        Assert.True(cleared.Version > second.Version);
    }

    [Fact]
    public async Task Index_WhenAClearedFileGrewPastItsOldLengthUnseen_HoldsOnlyWhatIsStored()
    {
        using var index = new UsageIndex(home);
        var token = TestContext.Current.CancellationToken;

        await EventLog.AppendAsync(home, new BlockEvent(Now, home, "s", "Bash", "build"), "1", token);
        await index.RefreshedAsync(token);
        await EventStorage.ClearedAsync(home, key: null, token);
        await EventLog.AppendAsync(home, new BlockEvent(Now, home, "s", "Grep", "search_text") { Text = new string('x', 500) }, "1", token);

        Assert.Equal("Grep", Assert.Single((await index.RefreshedAsync(token)).Blocks).Tool);
    }

    [Fact]
    public async Task Settings_ThatCannotBeRead_AreOff()
    {
        await SettingsFile.WriteAsync(home, Settings, TestContext.Current.CancellationToken);
        Assert.Equal(Settings, await SettingsFile.ReadAsync(home, TestContext.Current.CancellationToken));
        await File.WriteAllTextAsync(DashboardFolder.Settings(home), "{", TestContext.Current.CancellationToken);
        Assert.False((await SettingsFile.ReadAsync(home, TestContext.Current.CancellationToken)).Enabled);
    }

    [Theory]
    [InlineData("""{"enabled":true,"days":30,"megabytes":64,"capturedCharacters":10}""", true, 6)]
    [InlineData("""{"enabled":true,"days":30,"megabytes":64,"capturedCharacters":10,"secondsPerTurn":0}""", true, 0)]
    [InlineData("""{"enabled":true,"days":30,"megabytes":64,"capturedCharacters":10,"secondsPerTurn":600}""", true, 600)]
    [InlineData("""{"enabled":true,"days":30,"megabytes":64,"capturedCharacters":10,"secondsPerTurn":601}""", false, 6)]
    [InlineData("""{"enabled":true,"days":30,"megabytes":64,"capturedCharacters":10,"secondsPerTurn":-1}""", false, 6)]
    public async Task Settings_HoldTheSecondsOfAModelTurn_AndAFileFromBeforeThemKeepsItsValues(string text, bool enabled, int seconds)
    {
        await SettingsFile.WriteAsync(home, Settings, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(DashboardFolder.Settings(home), text, TestContext.Current.CancellationToken);

        var read = await SettingsFile.ReadAsync(home, TestContext.Current.CancellationToken);

        Assert.Equal((enabled, seconds), (read.Enabled, read.SecondsPerTurn));
    }

    [Fact]
    public async Task Index_ReadsACallStoredBeforeTimeWasRecorded_AndCountsNothingForIt()
    {
        const string Stored = """{"kind":"call","client":"c","version":"1","milliseconds":5,"inputCharacters":4,"outputCharacters":8,"surfaceTokens":1,"findings":[],"arguments":"{\"paths\":[\"a\",\"b\"]}","answer":"build UNCHANGED","tool":"build","outcome":"ok","at":"2026-12-30T10:00:00+00:00","repository":"/work/shop","session":"s"}""";
        var folder = Directory.CreateDirectory(Path.Combine(DashboardFolder.Events(home), "repo"));

        await File.WriteAllTextAsync(Path.Combine(folder.FullName, "old.jsonl"), Stored + "\n", TestContext.Current.CancellationToken);

        using var index = new UsageIndex(home);
        var snapshot = await index.RefreshedAsync(TestContext.Current.CancellationToken);

        Assert.Equal(5, Assert.Single(snapshot.Calls).Call.Milliseconds);
        Assert.Equal(new TimeSaved(0, 0, 0, 6), TimeFigures.Report(snapshot, 6).Total);
        Assert.Null(TimeFigures.Saved(snapshot.Calls[0].Call, 6));
    }

    [Fact]
    public async Task Folder_IsReadableByItsOwnerAlone()
    {
        await SettingsFile.WriteAsync(home, Settings, TestContext.Current.CancellationToken);

        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, new DirectoryInfo(DashboardFolder.Root(home)).UnixFileMode);
    }

    private async Task StoredAsync(string name, int days, int kilobytes)
    {
        var folder = Directory.CreateDirectory(Path.Combine(DashboardFolder.Events(home), "repo"));
        var path = Path.Combine(folder.FullName, name + ".jsonl");

        await File.WriteAllBytesAsync(path, new byte[kilobytes * 1024], TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(path, Now.UtcDateTime.AddDays(-days));
    }
}
