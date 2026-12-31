using System.Globalization;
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
    public async Task Limited_GivesTheIdsOfAgentsAnEighthOfTheSize_AndTheRestToTheCalls()
    {
        var agents = RepositoryIdentity.Key(AgentEvent.Shared);

        await StoredAsync("older-ids", days: 4, kilobytes: 5_000, agents);
        await StoredAsync("ids", days: 3, kilobytes: 100, agents);
        await StoredAsync("newest-ids", days: 1, kilobytes: 20, agents);
        await StoredAsync("oldest", days: 5, kilobytes: 200);
        await StoredAsync("older", days: 2, kilobytes: 400);
        await StoredAsync("newest", days: 1, kilobytes: 400);

        EventStorage.Limited(home, Settings, Now);

        Assert.Equal(["ids.jsonl", "newest-ids.jsonl", "newest.jsonl", "older.jsonl"], EventStorage.Files(home).Select(static file => file.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Limited_KeepsWhoMadeTheDeletedCalls_SoThatTheirNextReadIsNotTakenForAFirst()
    {
        var now = TimeProvider.System.GetUtcNow();
        var today = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        CallEvent[] calls = [Read(now.AddDays(-9), "old"), Read(now, "new")];

        foreach (var call in calls)
        {
            Assert.True(await EventLog.AppendAsync(home, call, "server", TestContext.Current.CancellationToken));
            Assert.True(await EventLog.AppendAsync(home, new AgentEvent(call.At, AgentEvent.Shared, "conversation") { Calls = [call.CallId ?? string.Empty] }, EventLog.BlockWriter, TestContext.Current.CancellationToken));
        }

        foreach (var file in EventStorage.Files(home).Where(file => !file.Name.StartsWith(today, StringComparison.Ordinal)))
            file.LastWriteTimeUtc = now.UtcDateTime.AddDays(-9);

        using var index = new UsageIndex(home);

        Assert.Equal([1_000, 0], (await index.RefreshedAsync(TestContext.Current.CancellationToken)).Calls.Select(static entry => entry.Call.BaselineTokens));
        Assert.Equal(1, EventStorage.Limited(home, DashboardSettings.Default with { Days = 5 }, now).Deleted);

        var left = Assert.Single((await index.RefreshedAsync(TestContext.Current.CancellationToken)).Calls);

        Assert.True(left.Unattributed);
        Assert.Null(left.Call.BaselineTokens);
        Assert.Equal(1, EventStorage.Limited(home, DashboardSettings.Default with { Days = 4 }, now).Deleted);
    }

    private static CallEvent Read(DateTimeOffset at, string id) => new(at, "/work/shop", "server", "read_text", "ok")
    {
        Client = "c",
        Version = "1",
        Milliseconds = 1,
        InputCharacters = 4,
        OutputCharacters = 4,
        CallId = id,
        Files = [new("file", 4_000, 1_000)],
    };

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

    private async Task StoredAsync(string name, int days, int kilobytes, string key = "repo")
    {
        var folder = Directory.CreateDirectory(Path.Combine(DashboardFolder.Events(home), key));
        var path = Path.Combine(folder.FullName, name + ".jsonl");

        await File.WriteAllBytesAsync(path, new byte[kilobytes * 1024], TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(path, Now.UtcDateTime.AddDays(-days));
    }
}
