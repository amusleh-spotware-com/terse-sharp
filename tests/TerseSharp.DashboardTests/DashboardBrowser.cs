using TerseSharp.DashboardTests;

[assembly: AssemblyFixture(typeof(DashboardBrowser))]

namespace TerseSharp.DashboardTests;

public sealed class DashboardBrowser : IAsyncLifetime
{
    private const float ExpectMilliseconds = 60_000;

    private static readonly string?[] Channels = ["chrome", "msedge", null];

    private IPlaywright? driver;
    private IBrowser? browser;

    public IBrowser Started => browser ?? throw new InvalidOperationException("no Chrome, Edge or Playwright Chromium could be started");

    public async ValueTask InitializeAsync()
    {
        Assertions.SetDefaultExpectTimeout(ExpectMilliseconds);
        driver = await Playwright.CreateAsync();

        foreach (var channel in Channels)
            browser ??= await LaunchedAsync(driver, channel);
    }

    public async ValueTask DisposeAsync()
    {
        if (browser is not null)
            await browser.CloseAsync();

        driver?.Dispose();
    }

    private static async Task<IBrowser?> LaunchedAsync(IPlaywright driver, string? channel)
    {
        try
        {
            return await driver.Chromium.LaunchAsync(new() { Channel = channel, Headless = true });
        }
        catch (PlaywrightException)
        {
            return null;
        }
    }
}
