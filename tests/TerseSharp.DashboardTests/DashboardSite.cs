using System.Collections.Concurrent;

namespace TerseSharp.DashboardTests;

internal sealed class DashboardSite : IAsyncDisposable
{
    private const int Patience = 60_000;
    private const string FailedLoad = "Failed to load resource";

    private readonly DashboardProcess process;
    private readonly IBrowserContext context;
    private readonly ConcurrentQueue<string> problems = new();
    private readonly List<string> expected = [];

    private volatile bool stopped;

    private DashboardSite(DashboardHome home, DashboardProcess process, IBrowserContext context, IPage page)
    {
        Home = home;
        Page = page;
        this.process = process;
        this.context = context;
        page.Console += Heard;
        page.PageError += Broke;
    }

    public DashboardHome Home { get; }

    public IPage Page { get; }

    public Uri Address => process.Address;

    public void Expect(string problem) => expected.Add(problem);

    public static Task<DashboardSite> StartAsync(DashboardBrowser browser, int width = 1280) => StartAsync(browser, static home => home.SeedAsync(), width);

    public static async Task<DashboardSite> StartAsync(DashboardBrowser browser, Func<DashboardHome, Task> seed, int width = 1280)
    {
        var home = new DashboardHome();

        await home.EnableAsync();
        await seed(home);

        var process = await DashboardProcess.StartAsync(home.Path);
        var context = await browser.Started.NewContextAsync(new() { ViewportSize = new() { Width = width, Height = 900 }, Permissions = ["clipboard-read", "clipboard-write"], ColorScheme = ColorScheme.Light });

        context.SetDefaultTimeout(Patience);

        return new(home, process, context, await context.NewPageAsync());
    }

    public async Task<DashboardSite> OpenAsync(string path = "")
    {
        await Page.GotoAsync($"http://{Address.Authority}/{path}#{process.Key}");
        await Expect(Page.GetByTestId("live")).ToHaveTextAsync("Live");

        return this;
    }

    public ILocator Find(string id) => Page.GetByTestId(id);

    public ILocator Tile(string id) => Page.GetByTestId(id).Locator("strong");

    public static ILocatorAssertions Expect(ILocator locator) => Assertions.Expect(locator);

    public void Stop()
    {
        stopped = true;
        process.Stop();
    }

    public async ValueTask DisposeAsync()
    {
        var broken = await Page.Locator("#blazor-error-ui").IsVisibleAsync();

        await context.CloseAsync();
        Page.Console -= Heard;
        Page.PageError -= Broke;
        process.Dispose();
        await Home.DisposeAsync();

        Assert.False(broken, "the page showed that something broke");

        Assert.Equal([], problems.Where(problem => !expected.Exists(part => problem.Contains(part, StringComparison.Ordinal))));
    }

    private void Heard(object? sender, IConsoleMessage message)
    {
        if (message.Type is "error" or "warning" && !IsOfTheStop(message.Text))
            problems.Enqueue(message.Text);
    }

    private bool IsOfTheStop(string problem) => stopped && problem.StartsWith(FailedLoad, StringComparison.Ordinal);

    private void Broke(object? sender, string error) => problems.Enqueue(error);
}
