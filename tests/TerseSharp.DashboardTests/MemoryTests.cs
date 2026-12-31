using System.Text.Json;
using System.Text.RegularExpressions;
using TerseSharp.Server;
using static TerseSharp.DashboardTests.DashboardSite;

namespace TerseSharp.DashboardTests;

public sealed partial class MemoryTests(DashboardBrowser browser)
{
    private const double Rounding = 0.11;
    private const double RoundingOfGigabytes = Rounding * 1024;

    [Fact]
    public async Task Overview_ShowsTheMemoryOfEveryServer_SplitBetweenTheRepositoriesItHolds()
    {
        await using var site = await (await StartAsync(browser, static async home =>
        {
            await home.SeedAsync();
            await RunningAsync(home, new(home.Shop, 300), new(home.Ledger, 100));
        })).OpenAsync();
        var bars = site.Find("card-memory").GetByTestId("bar");

        await Expect(bars.Locator("span")).ToHaveTextAsync(["shop", "ledger"]);
        await Expect(site.Find("tile-memory")).ToContainTextAsync("1 running server");

        var total = Megabytes(await site.Tile("tile-memory").InnerTextAsync());
        var shown = await bars.Locator("em").AllInnerTextsAsync();

        Assert.True(total > 10);
        Assert.All(shown, static text => Assert.StartsWith("about ", text, StringComparison.Ordinal));

        var rounding = total < 1024 ? Rounding : RoundingOfGigabytes;

        Assert.InRange(Megabytes(shown[0]), (total * 0.75) - rounding, (total * 0.75) + rounding);
        Assert.InRange(Megabytes(shown[1]), (total * 0.25) - rounding, (total * 0.25) + rounding);

        await bars.First.ClickAsync();
        await Expect(site.Page.Locator("h1")).ToHaveTextAsync("shop");
        await Expect(site.Tile("tile-memory")).ToHaveTextAsync(About);
        await Expect(site.Find("tile-memory")).ToContainTextAsync("held by 1 server");
    }

    [Fact]
    public async Task Repositories_SayWhichOnesAServerHolds_AndAWorktreeCountsAsItsMainCheckout()
    {
        await using var site = await (await StartAsync(browser, static async home =>
        {
            await home.SeedAsync();
            await RunningAsync(home, new(home.Shop, 300), new(await WorktreeAsync(home), 299));
        })).OpenAsync("repositories");
        var memory = site.Find("repository-card").GetByTestId("memory-now");

        await Expect(memory.First).ToHaveTextAsync("No running server has it loaded");
        await Expect(memory.Last).ToHaveTextAsync(Exact);
        await Expect(site.Find("card-memory").GetByTestId("bar").Locator("span")).ToHaveTextAsync(["shop"]);
        await Expect(site.Find("card-memory").GetByTestId("bar").Locator("em")).ToHaveTextAsync([await site.Tile("tile-memory").InnerTextAsync()]);

        await site.Find("repository-card").First.ClickAsync();
        await Expect(site.Tile("tile-memory")).ToHaveTextAsync("None");
        await Expect(site.Find("tile-memory")).ToContainTextAsync("no running server has it loaded");
    }

    [Fact]
    public async Task ServerOfAnOlderVersion_IsInTheTotal_AsNoRepository_AlsoBeforeTheFirstRecordedCall()
    {
        await using var site = await (await StartAsync(browser, static async home =>
        {
            var here = ServerPresence.Current();

            await RunningAsync(home);
            await File.WriteAllTextAsync(ServerRecords.PathOf(home.Path, here.Pid), JsonSerializer.Serialize(new { here.Pid, here.StartedUtc, here.Directory, here.Version }), TestContext.Current.CancellationToken);
        })).OpenAsync();

        await Expect(site.Find("no-calls")).ToBeVisibleAsync();
        await Expect(site.Find("tile-memory")).ToContainTextAsync("1 running server");
        await Expect(site.Find("card-memory").GetByTestId("bar").Locator("span")).ToHaveTextAsync(["No repository"]);
    }

    [Fact]
    public async Task WithoutARunningServer_NothingIsInUse_ThoughARecordWasLeftBehind()
    {
        await using var site = await (await StartAsync(browser, static async home =>
            await ServerRecords.WriteAsync(home.Path, ServerPresence.Current() with { Pid = 2147483646, Loaded = [new(home.Shop, 5)] }, TestContext.Current.CancellationToken))).OpenAsync();

        await Expect(site.Tile("tile-memory")).ToHaveTextAsync("0 B");
        await Expect(site.Find("tile-memory")).ToContainTextAsync("0 running servers");
        await Expect(site.Find("no-servers")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task RealServerThatRecordsNothing_IsShownForItsRepository_UntilItUnloads()
    {
        await using var site = await StartAsync(browser, static _ => Task.CompletedTask);

        await File.WriteAllTextAsync(Path.Join(site.Home.Shop, "Shop.csproj"), DashboardHome.Project, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Join(site.Home.Shop, "Cart.cs"), "public static class Cart;", TestContext.Current.CancellationToken);
        await using var server = await RecordingServer.StartAsync(site.Home);
        await SettingsFile.WriteAsync(site.Home.Path, DashboardSettings.Default with { Enabled = false }, TestContext.Current.CancellationToken);

        await server.CallAsync(speaker: null, "get_file_outline", new() { ["path"] = "Cart.cs" });
        await HeldAsync(site.Home, 1);
        await site.OpenAsync();
        await Expect(site.Find("no-calls")).ToBeVisibleAsync();
        await Expect(site.Tile("tile-memory")).ToHaveTextAsync(Exact);
        await Expect(site.Find("card-memory").GetByTestId("bar").Locator("span")).ToHaveTextAsync(["shop"]);

        await server.CallAsync(speaker: null, "unload_workspace", new() { ["workspace"] = "Shop" });
        await HeldAsync(site.Home, 0);
        await site.Find("nav-repositories").ClickAsync();
        await Expect(site.Find("no-repositories")).ToBeVisibleAsync();
        await Expect(site.Find("card-memory").GetByTestId("bar").Locator("span")).ToHaveTextAsync(["No repository"]);
    }

    private static async Task RunningAsync(DashboardHome home, params LoadedRoot[] loaded) =>
        await ServerRecords.WriteAsync(home.Path, await ServerRecords.StampedAsync(ServerPresence.Current() with { Loaded = loaded }, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

    private static async Task<string> WorktreeAsync(DashboardHome home)
    {
        var worktree = Directory.CreateDirectory(Path.Join(home.Path, "repos", "shop-fix")).FullName;
        var administration = Directory.CreateDirectory(Path.Join(home.Shop, ".git", "worktrees", "shop-fix")).FullName;

        await File.WriteAllTextAsync(Path.Join(worktree, ".git"), "gitdir: " + administration, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Join(administration, "commondir"), "../..", TestContext.Current.CancellationToken);

        return worktree;
    }

    private static async Task HeldAsync(DashboardHome home, int solutions)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        limit.CancelAfter(TimeSpan.FromSeconds(60));

        while ((await ServerRecords.ReadAllAsync(home.Path, limit.Token)).Live is not [{ Loaded: { } loaded }] || loaded.Count != solutions)
            await Task.Delay(50, limit.Token);
    }

    private static double Megabytes(string shown)
    {
        var parts = Amount.Match(shown);

        return double.Parse(parts.Groups["value"].Value, CultureInfo.InvariantCulture) * (parts.Groups["unit"].Value is "GB" ? 1024 : 1);
    }

    [GeneratedRegex(@"(?<value>[\d.]+) (?<unit>MB|GB)$")]
    private static partial Regex Amount { get; }

    [GeneratedRegex(@"^about \d+\.\d [MG]B$")]
    private static partial Regex About { get; }

    [GeneratedRegex(@"^(Memory in use now: )?\d+\.\d [MG]B$")]
    private static partial Regex Exact { get; }
}
