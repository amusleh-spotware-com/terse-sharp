namespace TerseSharp.E2ETests;

internal static class SyncCounters
{
    private const int Attempts = 240;

    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(250);

    public static async Task<string> ReadAsync(TerseServerFixture server)
    {
        var status = await server.CallAsync("workspace_status", new()
        {
            ["workspace"] = Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"),
            ["verbose"] = true,
        });
        var start = status.IndexOf(" gen=", StringComparison.Ordinal);

        return status[start..status.IndexOf(" lastSyncMs=", start, StringComparison.Ordinal)];
    }

    public static async Task<string> MovedAsync(TerseServerFixture server, string before)
    {
        var now = before;

        for (var attempt = 0; attempt < Attempts && string.Equals(now, before, StringComparison.Ordinal); attempt++)
        {
            await Task.Delay(Pause, TestContext.Current.CancellationToken);
            now = await ReadAsync(server);
        }

        return now;
    }
}
