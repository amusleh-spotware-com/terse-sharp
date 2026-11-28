namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class WorkspaceStatusHeapE2ETests(TerseServerFixture server)
{
    [Fact]
    public async Task WorkspaceStatus_Verbose_SplitsThisServersHeapIntoSurvivedAndAllocatedAndCountsTheSweep()
    {
        var verbose = await server.CallAsync("workspace_status", new() { ["verbose"] = true });
        var quiet = await server.CallAsync("workspace_status", []);

        Assert.Matches(
            @"this server's managed heap allocated=\d+MB( survivedLastGc=\d+MB fragmented=\d+MB committed=\d+MB lastGc=gen[012]#\d+ \((full|full, compacted|ephemeral - gen2 garbage still counts as survived)\)|, no collection has run so nothing is known live,) reclaims=\d+ deferred=\d+",
            verbose);
        Assert.DoesNotContain("managed heap allocated=", quiet, StringComparison.Ordinal);
    }
}
