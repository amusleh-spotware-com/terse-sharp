using TerseSharp.Core;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class RunStampTests
{
    [Fact]
    public async Task Taken_WhileAProjectChangeWaitsForItsReload_MovesWithEveryChange()
    {
        var token = TestContext.Current.CancellationToken;
        using var files = TemporarySolution.Create();
        using var registry = new WorkspaceRegistry(watch: true);
        await registry.LoadAsync(files.SolutionPath, token);
        var sync = Assert.Single(registry.All()).Sync;
        var loaded = await StampAsync(registry);

        await File.AppendAllTextAsync(files.ProjectPath, "\n", token);
        sync.Notice(files.ProjectPath);
        var project = await StampAsync(registry);

        await File.AppendAllTextAsync(files.OrderServicePath, "\n", token);
        sync.Notice(files.OrderServicePath);

        Assert.True(sync.Reloading);
        Assert.NotEqual(loaded, project);
        Assert.NotEqual(project, await StampAsync(registry));
    }

    private static async Task<string> StampAsync(WorkspaceRegistry registry)
    {
        Assert.True(await RunStamp.SyncedAsync(registry, TestContext.Current.CancellationToken));

        return RunStamp.Taken(registry, out var unavailable) ?? throw new InvalidOperationException(unavailable);
    }
}
