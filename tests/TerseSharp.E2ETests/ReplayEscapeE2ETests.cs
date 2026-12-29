namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class ReplayEscapeE2ETests(TerseServerFixture server)
{
    [Fact]
    public async Task LoadWorkspace_Replayed_NamesReloadAndReloadRunsItAgain()
    {
        var replayed = await DiscoverAsync(reload: false);

        for (var attempt = 0; attempt < 150 && !replayed.Contains("load_workspace UNCHANGED", StringComparison.Ordinal); attempt++)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
            replayed = await DiscoverAsync(reload: false);
        }

        var again = await DiscoverAsync(reload: true);

        Assert.Contains("load_workspace UNCHANGED", replayed, StringComparison.Ordinal);
        Assert.Contains("reload=true re-runs it", replayed, StringComparison.Ordinal);
        Assert.DoesNotContain("force=", replayed, StringComparison.Ordinal);
        Assert.Contains("FixtureSolution.slnx", again, StringComparison.Ordinal);
        Assert.DoesNotContain("UNCHANGED", again, StringComparison.Ordinal);
    }

    private Task<string> DiscoverAsync(bool reload) =>
        server.CallAsync("load_workspace", new() { ["path"] = TerseServerFixture.FixtureRoot, ["discover"] = true, ["reload"] = reload });
}
