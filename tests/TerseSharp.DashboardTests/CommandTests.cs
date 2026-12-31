namespace TerseSharp.DashboardTests;

public sealed class CommandTests : IAsyncDisposable
{
    private readonly DashboardHome home = new();

    public ValueTask DisposeAsync() => home.DisposeAsync();

    [Fact]
    public async Task Dashboard_IsOffUntilItIsEnabled()
    {
        var refused = await DashboardProcess.RunAsync(home.Path, "dashboard", "--no-browser");

        Assert.Equal(1, refused.Exit);
        Assert.Contains("the dashboard is off", refused.Output, StringComparison.Ordinal);
        Assert.Contains("remedy: run 'terse dashboard enable' first", refused.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(DashboardFolder.Root(home.Path)));
    }

    [Fact]
    public async Task EnableAndDisable_SwitchRecording_AndKeepTheOtherSettings()
    {
        await SettingsFile.WriteAsync(home.Path, DashboardSettings.Default with { Days = 9 }, TestContext.Current.CancellationToken);

        var enabled = await DashboardProcess.RunAsync(home.Path, "dashboard", "enable");

        Assert.Equal(0, enabled.Exit);
        Assert.StartsWith("recording is on - 9 days, 64 MB at most, in " + DashboardFolder.Root(home.Path), enabled.Output, StringComparison.Ordinal);
        Assert.Equal(DashboardSettings.Default with { Enabled = true, Days = 9 }, await home.SettingsAsync());

        var disabled = await DashboardProcess.RunAsync(home.Path, "dashboard", "disable");

        Assert.StartsWith("recording is off", disabled.Output, StringComparison.Ordinal);
        Assert.False((await home.SettingsAsync()).Enabled);
    }

    [Fact]
    public async Task Clear_DeletesTheEventsAndKeepsTheSettings()
    {
        await home.EnableAsync();
        await home.SeedAsync();

        var cleared = await DashboardProcess.RunAsync(home.Path, "dashboard", "clear");

        Assert.StartsWith("deleted 12 file(s)", cleared.Output, StringComparison.Ordinal);
        Assert.Empty(EventStorage.Files(home.Path));
        Assert.True((await home.SettingsAsync()).Enabled);
    }

    [Fact]
    public async Task Dashboard_WhoseTestRunIsGone_Stops()
    {
        await home.EnableAsync();

        using var owned = await DashboardProcess.StartAsync(home.Path);

        Assert.Equal(0, await owned.AbandonedAsync());
    }

    [Fact]
    public async Task Dashboard_StartedByAUser_GoesOnWhenItsInputEnds()
    {
        await home.EnableAsync();

        using var started = DashboardProcess.Launched(home.Path, ["dashboard", "--no-browser"], owner: string.Empty);

        started.StandardInput.Close();

        var line = await started.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<TimeoutException>(() => started.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken));
        started.Kill(entireProcessTree: true);

        Assert.StartsWith("dashboard  http://localhost:", line, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("80")]
    [InlineData("70000")]
    public async Task Port_OutOfRange_IsRefused(string port)
    {
        var refused = await DashboardProcess.RunAsync(home.Path, "dashboard", "--port", port);

        Assert.Equal(1, refused.Exit);
        Assert.Contains("--port takes 1024 to 65535", refused.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Port_InUse_IsRefused_AndWithoutOneTheNextFreeIsTaken()
    {
        await home.EnableAsync();

        using var first = await DashboardProcess.StartAsync(home.Path);
        var refused = await DashboardProcess.RunAsync(home.Path, "dashboard", "--no-browser", "--port", first.Address.Port.ToString(CultureInfo.InvariantCulture));

        Assert.Equal(1, refused.Exit);
        Assert.Contains("the port is in use", refused.Output, StringComparison.Ordinal);

        using var second = await DashboardProcess.StartAsync(home.Path, "--no-browser");
        using var third = await DashboardProcess.StartAsync(home.Path, "--no-browser");

        Assert.NotEqual(second.Address.Port, third.Address.Port);
        Assert.NotEqual(second.Key, third.Key);
    }
}
