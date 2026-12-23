using System.Globalization;
using System.Text.Json.Nodes;
using TerseSharp.Core;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class ServerPresenceTests : IDisposable
{
    private readonly DirectoryInfo home = Directory.CreateTempSubdirectory("terse-presence-");

    private static LiveServer Here => ServerPresence.Current() with { Directory = Fixtures.RepositoryRoot };

    public void Dispose() => home.Delete(recursive: true);

    [Fact]
    public async Task Judged_WhenNoServerEverRecordedItself_KeepsDenying() =>
        Assert.True((await JudgedAsync("cat README.md")).Denied);

    [Fact]
    public async Task Judged_WhileAServerStartedInThisDirectoryIsConnected_DeniesWithoutAReconnectHint()
    {
        await AnnounceAsync(Here);

        var verdict = await JudgedAsync("cat README.md");

        Assert.True(verdict.Denied);
        Assert.DoesNotContain("/mcp", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("cat README.md")]
    [InlineData("git log --stat -3 | head -80 && git status")]
    [InlineData("dotnet build; npm test")]
    public async Task Judged_WhenEveryRecordedServerIsGone_LetsTheCallThroughAndSaysHowToReconnect(string command)
    {
        await AnnounceAsync(Here with { StartedUtc = Here.StartedUtc.AddDays(-1) });

        var verdict = await JudgedAsync(command);
        var hook = JsonNode.Parse(ToolGuard.Render(verdict))!["hookSpecificOutput"]!.AsObject();

        Assert.False(verdict.Denied);
        Assert.False(hook.ContainsKey("permissionDecision"));
        Assert.False(hook.ContainsKey("updatedInput"));
        Assert.Contains("terse-sharp is not connected", hook["additionalContext"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("/mcp", hook["additionalContext"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Judged_WhenOnlyAnotherDirectorysServerIsConnected_StillDeniesAndNamesTheReconnect()
    {
        await AnnounceAsync(Here with { Directory = home.FullName });

        var verdict = await JudgedAsync("cat README.md");

        Assert.True(verdict.Denied);
        Assert.Contains("No connected terse-sharp server was started in this directory", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Judged_ForALongSleepWhileNoServerIsConnected_StillDeniesIt()
    {
        await AnnounceAsync(Here with { StartedUtc = Here.StartedUtc.AddDays(-1) });

        Assert.True((await JudgedAsync("sleep 90")).Denied);
    }

    [Fact]
    public async Task Announce_RemovesTheRecordsOfServersThatAreGone()
    {
        await AnnounceAsync(Here with { StartedUtc = Here.StartedUtc.AddDays(-1), Pid = 2147483646 });
        await AnnounceAsync(Here);

        Assert.Equal(Environment.ProcessId, Assert.Single(await LiveAsync()).Pid);
        Assert.Single(Directory.GetFiles(LiveFolder));
    }

    [Theory]
    [InlineData("sleep 100 && dotnet build")]
    [InlineData("sleep 100; cat src/TerseSharp.Core/EditGate.cs")]
    [InlineData("npm test ; sleep 100 ; cat README.md")]
    public async Task Judged_ForALongSleepBesideAReplacedCommandWhileNoServerIsConnected_StillDeniesTheSleep(string command)
    {
        await AnnounceAsync(Here with { StartedUtc = Here.StartedUtc.AddDays(-1) });

        var verdict = await JudgedAsync(command);

        Assert.True(verdict.Denied, command);
        Assert.Contains("is not how you wait", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Get-Date; Start-Sleep 60")]
    [InlineData("Stop-Process -Id 5; Start-Sleep 60")]
    [InlineData("Start-Sleep 60; Get-Content src/TerseSharp.Core/EditGate.cs")]
    public async Task Judged_ForALongStartSleepInABatchWhileNoServerIsConnected_StillDeniesIt(string command)
    {
        await AnnounceAsync(Here with { StartedUtc = Here.StartedUtc.AddDays(-1) });

        var verdict = await JudgedAsync(command, "PowerShell");

        Assert.True(verdict.Denied, command);
        Assert.Contains("Start-Sleep of more than 2 s", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Announce_BesideAHalfWrittenRecord_RecordsItselfAndLeavesTheOtherAlone()
    {
        Directory.CreateDirectory(LiveFolder);
        var other = Path.Combine(LiveFolder, "4242.json");
        await File.WriteAllTextAsync(other, "{\"Pid\":4242,", TestContext.Current.CancellationToken);

        Assert.True(await ServerPresence.AnnounceAsync(home.FullName, Here, [], TestContext.Current.CancellationToken));

        Assert.True(File.Exists(other));
        Assert.Equal(Environment.ProcessId, Assert.Single(await LiveAsync()).Pid);
    }

    [Fact]
    public async Task Judged_WhenTheOnlyRecordCannotBeRead_KeepsDenying()
    {
        Directory.CreateDirectory(LiveFolder);
        await File.WriteAllTextAsync(Path.Combine(LiveFolder, "4242.json"), "{", TestContext.Current.CancellationToken);

        Assert.True((await JudgedAsync("cat README.md")).Denied);
    }

    [Fact]
    public async Task Judged_WhileAnOlderServerThatNeverRecordedItselfIsRunning_KeepsDenying()
    {
        await ServerPresence.AnnounceAsync(home.FullName, Here with { Pid = 2147483646 }, [new(Environment.ProcessId, Here.StartedUtc)], TestContext.Current.CancellationToken);

        var verdict = await JudgedAsync("cat README.md");

        Assert.True(verdict.Denied);
        Assert.Contains("No connected terse-sharp server was started in this directory", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Live_ForAStartTimeTheClockMovedAFewSeconds_StillCountsTheServer()
    {
        await AnnounceAsync(Here with { StartedUtc = Here.StartedUtc.AddSeconds(-20) });

        Assert.Single(await LiveAsync());
    }

    [Fact]
    public async Task Live_ForARecordThatIsNotJson_SkipsIt()
    {
        await AnnounceAsync(Here);
        await File.WriteAllTextAsync(Path.Combine(home.FullName, ".terse", "live", "1.json"), "{", TestContext.Current.CancellationToken);

        Assert.Single(await LiveAsync());
    }

    private static readonly DateTime Started = new(2026, 12, 11, 13, 6, 0, DateTimeKind.Utc);

    [Fact]
    public void Update_WhileServersHoldTheFilesOnWindows_NamesEachOneAndWhatToDoFirst()
    {
        var answer = UpdateAdvice.Describe(new(
            "0.86.0",
            new ReleaseVersion(0, 88, 0, false),
            [new(6608, Started.AddDays(1)), new(15876, Started)],
            [new(15876, Started, "C:/Projects/app", "0.86.0")],
            LocksFiles: true));

        Assert.Equal(
            "installed 0.86.0, latest 0.88.0\nserver pid=15876 since=2026-12-11T13:06Z terse=0.86.0 directory=C:/Projects/app\nserver pid=6608 since=2026-12-12T13:06Z\n"
            + "Windows locks the files a running server uses, so the update fails while one runs: disconnect terse-sharp in each session above with /mcp, or close it, then run: dotnet tool update -g TerseSharp",
            answer);
    }

    [Theory]
    [InlineData(0, true, "run: dotnet tool update -g TerseSharp")]
    [InlineData(1, false, "run: dotnet tool update -g TerseSharp - each server above keeps its version until its session reconnects with /mcp")]
    public void Update_WhenNothingLocksTheFiles_NamesTheCommand(int servers, bool locks, string next) =>
        Assert.EndsWith("\n" + next, UpdateAdvice.Describe(new("0.86.0", null, [.. Enumerable.Range(1, servers).Select(pid => new ServerProcess(pid, Started))], [], locks)), StringComparison.Ordinal);

    [Fact]
    public void Update_WhenTheInstalledVersionIsTheLatest_SaysSo() =>
        Assert.Equal("installed 0.88.0, latest 0.88.0 - nothing to update", UpdateAdvice.Describe(new("0.88.0", new ReleaseVersion(0, 88, 0, false), [new(1, Started)], [], true)));

    [Theory]
    [InlineData("0.86.0", "NOTE terse 0.88.0 is installed; this server is 0.86.0 - reconnect with /mcp to use it")]
    [InlineData("0.88.0", null)]
    [InlineData("0.89.0", null)]
    public void InstalledVersion_ComparesTheToolStoreWithTheRunningServer(string running, string? notice)
    {
        foreach (var version in new[] { "0.86.0", "0.88.0" })
            home.CreateSubdirectory(string.Create(CultureInfo.InvariantCulture, $".store/tersesharp/{version}/tersesharp/{version}/tools/net11.0/any"));

        Assert.Equal(notice, InstalledVersion.Notice(Path.Combine(home.FullName, ".store", "tersesharp", "0.86.0", "tersesharp", "0.86.0", "tools", "net11.0", "any"), running));
        Assert.Null(InstalledVersion.Notice(home.FullName, running));
    }

    private string LiveFolder => ServerRecords.Folder(home.FullName);

    private Task<bool> AnnounceAsync(LiveServer server) => ServerPresence.AnnounceAsync(home.FullName, server, [], TestContext.Current.CancellationToken);

    private async Task<List<LiveServer>> LiveAsync() => (await ServerRecords.ReadAllAsync(home.FullName, TestContext.Current.CancellationToken)).Live;

    private Task<GuardVerdict> JudgedAsync(string command, string tool = "Bash") => GuardReach.JudgedAsync(
        ToolGuard.Inspect(tool, new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot),
        Fixtures.RepositoryRoot,
        home.FullName,
        TestContext.Current.CancellationToken);
}
