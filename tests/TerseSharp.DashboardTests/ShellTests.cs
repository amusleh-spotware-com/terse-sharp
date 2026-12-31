using static TerseSharp.DashboardTests.DashboardSite;

namespace TerseSharp.DashboardTests;

public sealed class ShellTests(DashboardBrowser browser)
{
    public static TheoryData<string, string> Pages => new()
    {
        { "overview", "hero" },
        { "calls", "calls" },
        { "sessions", "sessions" },
        { "repositories", "repository-card" },
        { "protection", "card-findings" },
        { "settings", "card-recording" },
    };

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task Menu_OpensEachPage_AndTheAddressOpensItAgain(string page, string content)
    {
        await using var site = await (await StartAsync(browser)).OpenAsync(page is "overview" ? "calls" : string.Empty);

        await site.Find("nav-" + page).ClickAsync();
        await Expect(site.Find(content).First).ToBeVisibleAsync();
        await Expect(site.Find("nav-" + page)).ToHaveClassAsync("active");
        await site.Page.ReloadAsync();
        await Expect(site.Find(content).First).ToBeVisibleAsync();
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task Page_OnAPhone_FitsTheWidthAndKeepsTheMenuInReach(string page, string content)
    {
        await using var site = await (await StartAsync(browser, width: 390)).OpenAsync(page is "overview" ? string.Empty : page);

        await Expect(site.Find(content).First).ToBeVisibleAsync();
        Assert.True(await site.Page.EvaluateAsync<int>("document.documentElement.scrollWidth") <= 390);
        await Expect(site.Find("nav-settings")).ToBeInViewportAsync();
        await Expect(site.Find("theme")).ToBeInViewportAsync();
    }

    [Fact]
    public async Task Logo_IsDrawnInTheMenu_AndIsTheIconOfTheTab()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();

        await Expect(site.Find("logo")).ToBeVisibleAsync();

        var drawn = await site.Find("logo").EvaluateAsync<string>("image => image.complete && image.naturalWidth > 0 ? image.src : ''");

        Assert.EndsWith("/icon.svg", drawn, StringComparison.Ordinal);
        Assert.Equal(drawn, await site.Page.EvaluateAsync<string>("document.querySelector('link[rel=icon]').href"));
    }

    [Theory]
    [InlineData(1, "8")]
    [InlineData(7, "8")]
    [InlineData(30, "9")]
    [InlineData(90, "9")]
    [InlineData(0, "9")]
    public async Task Period_ScopesEveryFigure(int days, string calls)
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();

        await site.Find(string.Create(CultureInfo.InvariantCulture, $"days-{days}")).ClickAsync();
        await Expect(site.Tile("tile-calls")).ToHaveTextAsync(calls);
        await site.Find("nav-calls").ClickAsync();
        await Expect(site.Find("range")).ToHaveTextAsync($"1-{calls} of {calls}");
    }

    [Fact]
    public async Task Repository_ScopesEveryPage()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();

        await site.Find("repository").SelectOptionAsync(new SelectOptionValue { Label = "ledger" });
        await Expect(site.Tile("tile-calls")).ToHaveTextAsync("1");
        await site.Find("nav-protection").ClickAsync();
        await Expect(site.Tile("tile-blocked")).ToHaveTextAsync("1");
        await site.Find("nav-sessions").ClickAsync();
        await Expect(site.Find("session")).ToHaveCountAsync(1);
        await site.Find("repository").SelectOptionAsync(string.Empty);
        await Expect(site.Find("session")).ToHaveCountAsync(2);
    }

    [Fact]
    public async Task Repository_WithoutACallInTheNewPeriod_StaysChosenByName()
    {
        await using var site = await (await StartAsync(browser, static async home =>
        {
            await home.AppendAsync(home.Call(home.Shop, DashboardHome.FirstSession, "build", 4, 4, 1));
            await home.AppendAsync(home.Call(home.Ledger, DashboardHome.SecondSession, "build", 4, 4, 3 * 24 * 60));
        })).OpenAsync();

        await site.Find("repository").SelectOptionAsync(new SelectOptionValue { Label = "ledger" });
        await site.Find("days-1").ClickAsync();
        await Expect(site.Find("no-calls")).ToBeVisibleAsync();
        await Expect(site.Find("repository").Locator("option:checked")).ToHaveTextAsync("ledger");
        await site.Find("repository").SelectOptionAsync(string.Empty);
        await Expect(site.Tile("tile-calls")).ToHaveTextAsync("1");
    }

    [Fact]
    public async Task PeriodThatStartsBeforeTheFirstRecord_SaysSinceWhen()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();
        var first = TimeZoneInfo.ConvertTime(site.Home.Now.AddDays(-10), TimeZoneInfo.Local);

        await Expect(site.Tile("tile-calls")).ToHaveTextAsync("8");
        await Expect(site.Find("since")).ToHaveCountAsync(0);
        await site.Find("days-30").ClickAsync();
        await Expect(site.Find("since")).ToHaveTextAsync("Recorded since " + first.ToString("MMM d, HH:mm", CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task PageLeftOpen_AsksAgainEveryMinute_SoThePeriodEndsNow()
    {
        await using var site = await StartAsync(browser);

        await site.Page.Clock.InstallAsync();
        await site.OpenAsync();
        await Expect(site.Tile("tile-calls")).ToHaveTextAsync("8");

        var asked = site.Page.WaitForRequestAsync("**/api/overview*");

        await site.Page.RouteAsync("**/api/changes*", static route => route.FulfillAsync(new() { ContentType = "application/json", Body = """{"version":1,"recording":true}""" }), new() { Times = 1 });
        await site.Page.Clock.FastForwardAsync(61_000);
        await asked;
    }

    [Fact]
    public async Task NewCalls_AppearByThemselves_UnlessPaused()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();

        await Expect(site.Tile("tile-calls")).ToHaveTextAsync("8");
        await site.Home.AppendAsync(site.Home.Call(site.Home.Shop, DashboardHome.FirstSession, "clean", 4, 4, 0));
        await Expect(site.Tile("tile-calls")).ToHaveTextAsync("9");
        await Expect(site.Find("latest").First).ToContainTextAsync("clean");

        await site.Find("live").ClickAsync();
        await Expect(site.Find("live")).ToHaveTextAsync("Paused");
        await site.Home.AppendAsync(site.Home.Call(site.Home.Shop, DashboardHome.FirstSession, "gate", 4, 4, 0));
        await site.Page.WaitForResponseAsync(static response => response.Url.Contains("/api/changes", StringComparison.Ordinal));
        await Expect(site.Tile("tile-calls")).ToHaveTextAsync("9");
        await site.Find("live").ClickAsync();
        await Expect(site.Tile("tile-calls")).ToHaveTextAsync("10");
    }

    [Fact]
    public async Task AServerThatStoppedAnswering_IsShownAsOffline_AndPickedUpAgain()
    {
        await using var site = await StartAsync(browser);

        site.Expect("ERR_FAILED");
        await site.Page.Clock.InstallAsync();
        await site.OpenAsync();
        await Expect(site.Tile("tile-calls")).ToHaveTextAsync("8");

        var held = site.Page.WaitForRequestAsync("**/api/changes*");

        await site.Page.RouteAsync("**/api/changes*", static _ => Task.CompletedTask);
        await site.Home.AppendAsync(site.Home.Call(site.Home.Shop, DashboardHome.FirstSession, "clean", 4, 4, 0));
        await held;
        await site.Page.Clock.FastForwardAsync(120_000);
        await Expect(site.Find("live")).ToHaveTextAsync("Offline");

        await site.Page.UnrouteAsync("**/api/changes*");
        await site.Page.Clock.FastForwardAsync(120_000);
        await site.Home.AppendAsync(site.Home.Call(site.Home.Shop, DashboardHome.FirstSession, "gate", 4, 4, 0));
        await Expect(site.Tile("tile-calls")).ToHaveTextAsync("10");
        await Expect(site.Find("live")).ToHaveTextAsync("Live");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhenTheServerStops_ThePageSaysSoAndKeepsItsNumbers(bool isAnsweredWithAStatus)
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();

        await Expect(site.Tile("tile-calls")).ToHaveTextAsync("8");
        site.Stop();

        if (isAnsweredWithAStatus)
        {
            await site.Page.RouteAsync("**/api/changes*", static route => route.FulfillAsync(new() { Status = 503 }));
            await site.Page.WaitForResponseAsync(static response => response.Status is 503);
        }

        await Expect(site.Find("lost")).ToBeVisibleAsync();
        await Expect(site.Find("live")).ToHaveTextAsync("Offline");
        await Expect(site.Tile("tile-calls")).ToHaveTextAsync("8");
    }

    [Fact]
    public async Task AnErrorStatus_WhileTheServerRuns_IsStillAProblemOfThePage()
    {
        var site = await (await StartAsync(browser)).OpenAsync();

        await Expect(site.Tile("tile-calls")).ToHaveTextAsync("8");
        await site.Page.RouteAsync("**/api/changes*", static route => route.FulfillAsync(new() { Status = 503 }));
        await site.Home.AppendAsync(site.Home.Call(site.Home.Shop, DashboardHome.FirstSession, "clean", 4, 4, 0));
        await Expect(site.Find("lost")).ToBeVisibleAsync();

        var failure = await Assert.ThrowsAnyAsync<Xunit.Sdk.XunitException>(() => site.DisposeAsync().AsTask());

        Assert.Contains("Failed to load resource", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Key_LeavesTheAddressAtOnce_AndWithoutItNothingIsShown()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();

        Assert.DoesNotContain(site.Address.Fragment, site.Page.Url, StringComparison.Ordinal);
        site.Expect("401");
        await site.Page.EvaluateAsync("sessionStorage.clear()");
        await site.Page.ReloadAsync();
        await Expect(site.Find("unauthorized")).ToContainTextAsync("This tab has no valid key");
        await Expect(site.Find("hero")).ToHaveCountAsync(0);
        await Expect(site.Find("live")).ToHaveTextAsync("No key");
    }

    [Fact]
    public async Task LeavingAPageWhileItRefreshes_KeepsTheNextOneLive()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();

        await Expect(site.Tile("tile-calls")).ToHaveTextAsync("8");
        await site.Page.RouteAsync("**/api/overview*", static async route =>
        {
            await Task.Delay(1_500, TestContext.Current.CancellationToken);
            await route.ContinueAsync();
        });

        var refreshing = site.Page.WaitForRequestAsync("**/api/overview*");

        await site.Home.AppendAsync(site.Home.Call(site.Home.Shop, DashboardHome.FirstSession, "clean", 4, 4, 0));
        await refreshing;
        await site.Find("nav-calls").ClickAsync();
        await Expect(site.Find("call")).ToHaveCountAsync(9);
        await site.Home.AppendAsync(site.Home.Call(site.Home.Shop, DashboardHome.FirstSession, "gate", 4, 4, 0));
        await Expect(site.Find("call")).ToHaveCountAsync(10);
    }

    [Fact]
    public async Task Theme_FollowsTheSystem_AndTheChoiceIsRemembered()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();
        const string Surface = "getComputedStyle(document.body).backgroundColor";

        await Expect(site.Find("theme")).ToHaveTextAsync("Light");
        Assert.Equal("rgb(246, 247, 249)", await site.Page.EvaluateAsync<string>(Surface));
        await site.Find("theme").ClickAsync();
        await Expect(site.Find("theme")).ToHaveTextAsync("Dark");
        Assert.Equal("rgb(11, 12, 14)", await site.Page.EvaluateAsync<string>(Surface));
        await site.Page.ReloadAsync();
        await Expect(site.Find("theme")).ToHaveTextAsync("Dark");
    }

    [Fact]
    public async Task UnknownAddress_ShowsAPageThatSaysSo()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("nowhere");

        await Expect(site.Find("not-found")).ToBeVisibleAsync();
        await site.Find("nav-overview").ClickAsync();
        await Expect(site.Find("hero")).ToBeVisibleAsync();
    }
}
