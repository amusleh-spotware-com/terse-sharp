using System.Text.Json;
using TerseSharp.Core;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class LiveRecordTests : IDisposable
{
    private readonly DirectoryInfo home = Directory.CreateTempSubdirectory("terse-live-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Own => ServerRecords.PathOf(home.FullName, Environment.ProcessId);

    public void Dispose() => home.Delete(recursive: true);

    [Fact]
    public async Task LoadedSet_IsRecordedWithEveryLoadEvictionAndUnload_AndOnlyBetweenTheFirstRequestAndTheExit()
    {
        using var record = new LiveRecord(home.FullName);
        using var registry = new WorkspaceRegistry(maxWorkspaces: 1, watch: false);

        await registry.LoadAsync(Fixtures.SolutionPath, Token);
        Assert.False(await record.FollowedAsync(registry, Token));
        Assert.False(File.Exists(Own));

        await record.AnnouncedAsync([], Token);
        Assert.Equal([new LoadedRoot(registry.All()[0].Root, registry.All()[0].Load.DocumentCount)], await LoadedAsync());
        Assert.True((await LoadedAsync())[0].Files > 10);

        await registry.LoadAsync(Fixtures.RazorSolutionPath, Token);
        Assert.True(await record.FollowedAsync(registry, Token));
        Assert.Equal([Path.GetDirectoryName(Fixtures.RazorSolutionPath)], (await LoadedAsync()).Select(static loaded => loaded.Root));

        registry.Unload(Fixtures.RazorSolutionPath);
        await record.FollowedAsync(registry, Token);
        Assert.Empty(await LoadedAsync());

        await record.RetireAsync(Token);
        Assert.False(await record.FollowedAsync(registry, Token));
        Assert.False(File.Exists(Own));
    }

    [Fact]
    public async Task LoadedSetChanged_IsToldOfEveryChange_AndNotOfALoadThatFoundItsSolution()
    {
        List<string> told = [];
        using var registry = new WorkspaceRegistry(maxWorkspaces: 1, watch: false)
        {
            LoadedSetChanged = changed => told.Add(string.Join(',', changed.All().Select(static loaded => Path.GetFileName(loaded.SolutionPath)))),
        };

        await registry.LoadAsync(Fixtures.SolutionPath, Token);
        await registry.LoadAsync(Fixtures.SolutionPath, Token);
        await registry.LoadAsync(Fixtures.RazorSolutionPath, Token);
        registry.Unload(Fixtures.RazorSolutionPath);
        registry.Unload(Fixtures.RazorSolutionPath);

        Assert.Equal([Path.GetFileName(Fixtures.SolutionPath), Path.GetFileName(Fixtures.RazorSolutionPath), string.Empty], told);
    }

    [Fact]
    public async Task Memory_IsReadForLiveServersOnly_AlsoForOneOfAnOlderVersion()
    {
        var here = ServerPresence.Current();

        await ServerRecords.WriteAsync(home.FullName, here with { Pid = 2147483646 }, Token);
        await File.WriteAllTextAsync(Own, JsonSerializer.Serialize(new { here.Pid, here.StartedUtc, here.Directory, here.Version }), Token);

        var measured = Assert.Single(await ServerMemory.ReadAsync(home.FullName, Token));

        Assert.Equal(here.Pid, measured.Server.Pid);
        Assert.Null(measured.Server.Loaded);
        Assert.InRange(measured.Bytes, 10L << 20, 64L << 30);
    }

    private async Task<IReadOnlyList<LoadedRoot>> LoadedAsync() =>
        Assert.Single((await ServerRecords.ReadAllAsync(home.FullName, Token)).Live).Loaded ?? throw new InvalidOperationException("nothing recorded");
}
