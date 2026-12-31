using static TerseSharp.DashboardTests.DashboardSite;

namespace TerseSharp.DashboardTests;

public sealed class TimeTests(DashboardBrowser browser)
{
    [Fact]
    public async Task Tile_ShowsTheTimeWithBothCountsAndTheAssumption_AndFollowsPeriodAndRepository()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();
        var tile = site.Find("tile-time");

        await Expect(site.Tile("tile-time")).ToHaveTextAsync("3 min 36 s");
        await Expect(tile).ToContainTextAsync("1 run not repeated, 6 round trips not made at 6 s each");

        await site.Find("days-30").ClickAsync();
        await Expect(site.Tile("tile-time")).ToHaveTextAsync("14 min");
        await Expect(tile).ToContainTextAsync("1 run not repeated, 106 round trips not made at 6 s each");

        await site.Find("days-7").ClickAsync();
        await site.Find("repository").SelectOptionAsync(new SelectOptionValue { Label = "shop" });
        await Expect(site.Tile("tile-time")).ToHaveTextAsync("36 s");
        await Expect(tile).ToContainTextAsync("0 runs not repeated, 6 round trips not made at 6 s each");
    }

    [Theory]
    [InlineData(0, "3 min", "6 round trips not made, left out of the time")]
    [InlineData(60, "9 min", "6 round trips not made at 60 s each")]
    public async Task SecondsPerTurn_CountForCallsRecordedBeforeTheyWereChanged(int seconds, string total, string note)
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("settings");

        await site.Find("turn-seconds").FillAsync(seconds.ToString(CultureInfo.InvariantCulture));
        await site.Find("save").ClickAsync();
        await Expect(site.Find("told")).ToHaveTextAsync("Saved");
        await site.Find("nav-overview").ClickAsync();
        await Expect(site.Tile("tile-time")).ToHaveTextAsync(total);
        await Expect(site.Find("tile-time")).ToContainTextAsync(note);
    }

    [Fact]
    public async Task Card_SplitsTheTimeByItsSource_RanksTheTools_AndSaysWhatIsLeftOut()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();
        var card = site.Find("card-time");

        await Expect(card.GetByTestId("time-parts").Locator("li")).ToHaveTextAsync(["Runs not repeated 3 min", "Round trips not made 36 s"]);
        await Expect(card.GetByTestId("bar").Locator("span")).ToHaveTextAsync(["build", "get_symbol_source", "search_text"]);
        await Expect(card.GetByTestId("bar").Locator("em")).ToHaveTextAsync(["3 min", "24 s", "12 s"]);

        await card.GetByTestId("time-method").Locator("summary").ClickAsync();
        await Expect(card.GetByTestId("time-method").Locator("p")).ToBeVisibleAsync();
        await Expect(card.GetByTestId("time-method")).ToContainTextAsync("one model turn; a file that the agent had read already needed no call, so reading it again takes one off. A turn is taken as 6 s");
        await Expect(card.GetByTestId("time-method")).ToContainTextAsync("Whether one call is faster than a built-in tool is not known, so it is not counted.");

        await card.GetByTestId("bar").First.ClickAsync();
        await Expect(site.Find("tool")).ToHaveValueAsync("build");
    }

    [Fact]
    public async Task Card_HasATableTwinThatAddsUpToTheTile()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();

        await site.Find("table-time").ClickAsync();

        var rows = site.Find("time-table").Locator("tr");

        await Expect(rows.Nth(0).Locator("th")).ToHaveTextAsync(["Tool", "Runs", "Round trips", "Total"]);
        await Expect(rows.Nth(1).Locator("td")).ToHaveTextAsync(["build", "3 min 1 run", "0 s 0 round trips", "3 min"]);
        await Expect(rows.Nth(2).Locator("td")).ToHaveTextAsync(["get_symbol_source", "0 s 0 runs", "24 s 4 round trips", "24 s"]);
        await Expect(rows.Nth(3).Locator("td")).ToHaveTextAsync(["search_text", "0 s 0 runs", "12 s 2 round trips", "12 s"]);
        await Expect(rows.Last.Locator("td")).ToHaveTextAsync(["All tools", "3 min 1 run", "36 s 6 round trips", "3 min 36 s"]);
    }

    [Fact]
    public async Task Loss_StaysVisibleAsANegativeTime_WithoutABar()
    {
        await using var site = await (await StartAsync(browser, static home =>
            home.AppendAsync(home.Call(home.Shop, DashboardHome.FirstSession, "analyze", 4, 4, 1) with { Milliseconds = 95_000, RepeatedRunMilliseconds = 5_000 }))).OpenAsync();
        var bar = site.Find("card-time").GetByTestId("bar");

        await Expect(site.Tile("tile-time")).ToHaveTextAsync("-1 min 30 s");
        await Expect(bar.Locator("em")).ToHaveTextAsync("-1 min 30 s");
        await Expect(bar.Locator("b")).ToHaveAttributeAsync("style", "width:0%");
        await Expect(site.Find("time-parts").Locator("li").First).ToHaveTextAsync("Runs not repeated -1 min 30 s");
    }

    [Fact]
    public async Task WithoutATimeSaving_TheTileAndTheCardClaimNothing()
    {
        await using var site = await (await StartAsync(browser, static home => home.AppendAsync(home.Call(home.Shop, DashboardHome.FirstSession, "search_text", 4, 4, 1)))).OpenAsync();

        await Expect(site.Tile("tile-time")).ToHaveTextAsync("0 s");
        await Expect(site.Find("card-time")).ToContainTextAsync("Nothing in this period.");
        await Expect(site.Find("card-time").Locator(".split")).ToHaveCountAsync(0);
    }

    [Theory]
    [InlineData("build", "3 min: 1 run not repeated, 0 round trips not made at 6 s each")]
    [InlineData("search_text", "12 s: 0 runs not repeated, 2 round trips not made at 6 s each")]
    [InlineData("add_member", "none counted")]
    public async Task Drawer_SaysWhatTheTimeSavingIsMadeOf(string tool, string expected)
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("calls?tool=" + tool);

        await site.Find("call").First.ClickAsync();
        await Expect(site.Find("time-saved")).ToHaveTextAsync(expected);
    }
}
