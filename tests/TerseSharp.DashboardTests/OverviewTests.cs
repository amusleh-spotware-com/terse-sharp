using static TerseSharp.DashboardTests.DashboardSite;

namespace TerseSharp.DashboardTests;

public sealed class OverviewTests(DashboardBrowser browser)
{
    [Fact]
    public async Task Headline_ShowsSavedTokensAgainstTheBuiltInCostOfMeasuredCallsOnly()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();

        await Expect(site.Find("saved")).ToHaveTextAsync("5,675");
        await Expect(site.Find("hero")).ToContainTextAsync("95% less than the built-in tools would have printed, over 3 measured calls");
        await Expect(site.Find("hero")).ToContainTextAsync("Used by TerseSharp 325");
        await Expect(site.Find("money")).ToHaveCountAsync(0);

        await site.Find("method").Locator("summary").ClickAsync();
        await Expect(site.Find("method").Locator("p").First).ToBeVisibleAsync();
        await Expect(site.Find("method")).ToContainTextAsync("Tokens are an estimate");
        await Expect(site.Find("method")).ToContainTextAsync("at most 25,000 tokens, counted once for each agent and again after the file changed or the conversation was compacted");
    }

    [Theory]
    [InlineData("tile-in", "310", "+300")]
    [InlineData("tile-out", "765", "+755")]
    [InlineData("tile-calls", "8", "+7")]
    [InlineData("tile-calls", "8", "3 refused or failed")]
    [InlineData("tile-prevented", "5", "1 security finding")]
    [InlineData("tile-sessions", "2", "+1")]
    [InlineData("tile-sessions", "2", "2 repositories")]
    [InlineData("tile-speed", "40 ms", "95% within 6.0 s")]
    public async Task Tile_ShowsItsFigureAndTheChangeAgainstThePeriodBefore(string tile, string value, string note)
    {
        await using var site = await (await StartAsync(browser, static async home =>
        {
            await home.SeedAsync();
            await home.AppendAsync(new BlockEvent(home.Now.AddDays(-15), home.Shop, "claude", "Grep", "search_text"));
        })).OpenAsync();

        await Expect(site.Tile(tile)).ToHaveTextAsync(value);
        await Expect(site.Find(tile)).ToContainTextAsync(note);
    }

    [Fact]
    public async Task Price_SetInSettings_TurnsSavedTokensIntoMoney()
    {
        await using var site = await (await StartAsync(browser, static async home =>
        {
            await home.SeedAsync();
            await SettingsFile.WriteAsync(home.Path, DashboardSettings.Default with { Enabled = true, PricePerMillion = 200 }, TestContext.Current.CancellationToken);
        })).OpenAsync();

        await Expect(site.Find("money")).ToContainTextAsync("about $1.14 at your price");
    }

    [Theory]
    [InlineData("card-cost", "table-cost", "Built-in tools", "TerseSharp")]
    [InlineData("card-traffic", "table-traffic", "Out: answers", "In: arguments")]
    [InlineData("card-calls", "table-calls", "Answered", "Refused or failed")]
    public async Task TimeChart_AnswersHoverAndArrowKeysWithEverySeries_AndHasATableTwin(string chart, string table, string first, string second)
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();
        var card = site.Find(chart);
        var tip = card.GetByTestId("tip");

        await card.GetByTestId("hit").Last.HoverAsync();
        await Expect(tip).ToContainTextAsync(first);
        await Expect(tip).ToContainTextAsync(second);
        await site.Find("nav-overview").HoverAsync();
        await Expect(tip).ToHaveCountAsync(0);

        await card.Locator(".plot").FocusAsync();
        await site.Page.Keyboard.PressAsync("ArrowLeft");
        var last = await tip.Locator("span").First.TextContentAsync();
        await site.Page.Keyboard.PressAsync("ArrowLeft");
        await Expect(tip.Locator("span").First).Not.ToHaveTextAsync(last ?? string.Empty);
        await site.Page.Keyboard.PressAsync("ArrowRight");
        await Expect(tip.Locator("span").First).ToHaveTextAsync(last ?? string.Empty);
        await site.Page.Keyboard.PressAsync("Escape");
        await Expect(tip).ToHaveCountAsync(0);

        await site.Find(table).ClickAsync();
        await Expect(card.Locator("th")).ToHaveTextAsync(["When", first, second]);
        await Expect(card.Locator("tbody tr")).ToHaveCountAsync(29);
        await site.Find(table).ClickAsync();
        await Expect(card.Locator(".plot")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task CostChart_TableAddsUpToTheHeadline()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();

        await site.Find("table-cost").ClickAsync();
        await Expect(site.Find("card-cost").Locator("tbody tr").First).ToBeVisibleAsync();

        var cells = await site.Find("card-cost").Locator("tbody td.number").AllTextContentsAsync();
        long[] figures = [.. cells.Select(static cell => long.Parse(cell, NumberStyles.AllowThousands, CultureInfo.InvariantCulture))];

        Assert.Equal(6_000, figures.Index().Where(static cell => cell.Index % 2 is 0).Sum(static cell => cell.Item));
        Assert.Equal(325, figures.Index().Where(static cell => cell.Index % 2 is 1).Sum(static cell => cell.Item));
    }

    [Theory]
    [InlineData("metric-calls", "replace_symbol", "2")]
    [InlineData("metric-out", "search_text", "300")]
    [InlineData("metric-saved", "build", "2,975")]
    [InlineData("metric-time", "build", "6.0 s")]
    public async Task Tools_AreRankedByTheChosenMeasure(string metric, string tool, string value)
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();

        await site.Find(metric).ClickAsync();

        var top = site.Find("card-tools").GetByTestId("bar").First;

        await Expect(top.Locator("span")).ToHaveTextAsync(tool);
        await Expect(top.Locator("em")).ToHaveTextAsync(value);
        await top.ClickAsync();
        await Expect(site.Find("tool")).ToHaveValueAsync(tool);
    }

    [Fact]
    public async Task Tools_TableListsEveryFigureAndSaysWhatIsNotMeasured()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();

        await site.Find("table-tools").ClickAsync();

        await Expect(Row(site, "replace_symbol").Locator("td")).ToHaveTextAsync(["replace_symbol", "2", "2", "200", "100", "not measured", "30 ms", "40 ms"]);
        await Expect(Row(site, "read_text").Locator("td")).ToHaveTextAsync(["read_text", "1", "0", "10", "100", "900", "10 ms", "10 ms"]);
        await Row(site, "build").Locator("a").ClickAsync();
        await Expect(site.Find("call")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task Tools_PastEight_FoldBehindAButton()
    {
        await using var site = await (await StartAsync(browser, static async home =>
        {
            foreach (var tool in Enumerable.Range(1, 11))
                await home.AppendAsync(home.Call(home.Shop, DashboardHome.FirstSession, "tool_" + tool.ToString(CultureInfo.InvariantCulture), 4, 4, tool));
        })).OpenAsync();
        var card = site.Find("card-tools");

        await Expect(card.GetByTestId("bar")).ToHaveCountAsync(8);
        await card.GetByTestId("more").ClickAsync();
        await Expect(card.GetByTestId("bar")).ToHaveCountAsync(11);
        await card.GetByTestId("more").ClickAsync();
        await Expect(card.GetByTestId("bar")).ToHaveCountAsync(8);
    }

    [Fact]
    public async Task HeatMap_CountsCallsInTheirLocalHour()
    {
        await using var site = await (await StartAsync(browser, static async home =>
        {
            foreach (var _ in Enumerable.Range(0, 3))
                await home.AppendAsync(home.Call(home.Shop, DashboardHome.FirstSession, "build", 4, 4, 0.1));
        })).OpenAsync();
        var local = TimeZoneInfo.ConvertTime(site.Home.Now.AddMinutes(-0.1), TimeZoneInfo.Local);

        await Expect(site.Find("card-hours").GetByTestId("heat-readout")).ToContainTextAsync("up to 3 calls");
        await site.Find(string.Create(CultureInfo.InvariantCulture, $"heat-{(int)local.DayOfWeek}-{local.Hour}")).HoverAsync();
        await Expect(site.Find("heat-readout")).ToContainTextAsync("3 calls");
        await Expect(site.Find("heat-readout")).ToContainTextAsync(local.DayOfWeek.ToString());
    }

    [Fact]
    public async Task LatestCalls_AreNewestFirst_AndOpenTheCall()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();

        await Expect(site.Find("card-latest").GetByTestId("latest").Locator("b")).ToHaveTextAsync(["build", "get_symbol", "search_text", "add_member", "replace_symbol", "replace_symbol", "get_symbol_source"]);
        await site.Find("latest").Last.ClickAsync();
        await Expect(site.Find("drawer").Locator("h2")).ToHaveTextAsync("get_symbol_source");
    }

    [Fact]
    public async Task Repositories_AreRankedBySavings_AndOpenTheRepository()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();
        var bars = site.Find("card-repositories").GetByTestId("bar");

        await Expect(bars.Locator("span")).ToHaveTextAsync(["ledger", "shop"]);
        await Expect(bars.Locator("em")).ToHaveTextAsync(["2,975", "2,700"]);
        await bars.Last.ClickAsync();
        await Expect(site.Page.Locator("h1")).ToHaveTextAsync("shop");
    }

    [Fact]
    public async Task Links_LeadToEveryCallAndEveryRepository()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync();

        await site.Page.GetByText("All calls").ClickAsync();
        await Expect(site.Find("calls")).ToBeVisibleAsync();
        await site.Find("nav-overview").ClickAsync();
        await site.Find("card-repositories").GetByText("All repositories").ClickAsync();
        await Expect(site.Find("repository-card")).ToHaveCountAsync(2);
    }

    [Fact]
    public async Task WithoutACall_ThePageSaysSoInsteadOfShowingZeros()
    {
        await using var site = await (await StartAsync(browser, static _ => Task.CompletedTask)).OpenAsync();

        await Expect(site.Find("no-calls")).ToContainTextAsync("No calls in this period");
        await Expect(site.Find("hero")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Loss_IsSaidAsALoss_InTheHeadlineAndAmongTheTools()
    {
        await using var site = await (await StartAsync(browser, static home => home.AppendAsync(home.Call(home.Shop, DashboardHome.FirstSession, "run_tests", 4, 400, 1) with { BaselineCharacters = 0 }))).OpenAsync();

        await Expect(site.Find("saved")).ToHaveTextAsync("-100");
        await Expect(site.Find("hero")).ToContainTextAsync("100 tokens more than the built-in tools would have printed, over 1 measured call of 1");
        await site.Find("metric-saved").ClickAsync();
        await Expect(site.Find("card-tools").GetByTestId("bar").Locator("em")).ToHaveTextAsync("-100");
        await Expect(site.Find("card-hours").GetByTestId("heat-readout")).ToContainTextAsync("up to 1 call");
    }

    [Theory]
    [InlineData("", "Median call", "Half of the calls took this long or less")]
    [InlineData("calls", "Tokens in", "The arguments of every call as JSON")]
    [InlineData("sessions", "Length", "From the first to the last call in this period")]
    [InlineData("repositories", "Repositories", "A worktree or a subfolder counts as its main checkout.")]
    [InlineData("protection", "Built-in tools blocked", "One command counts once.")]
    public async Task EveryPage_SaysWhatItsNumbersMean(string page, string figure, string meaning)
    {
        await using var site = await (await StartAsync(browser)).OpenAsync(page);
        var definitions = site.Find("definitions");

        await definitions.Locator("summary").ClickAsync();
        await Expect(definitions.Locator("dt").Filter(new() { HasText = figure }).First).ToBeVisibleAsync();
        await Expect(definitions).ToContainTextAsync(meaning);
    }

    [Fact]
    public async Task SeveralAgentsOnOneServer_AreEachCreditedForTheirOwnRead_AndAnUnknownOneIsLeftOut()
    {
        await using var site = await (await StartAsync(browser, static async home =>
        {
            var read = home.Call(home.Shop, DashboardHome.FirstSession, "read_text", 4, 400, 5) with { Files = DashboardHome.Sources(1, 1_000) };

            await home.AppendAsync(read with { CallId = "first" });
            await home.AppendAsync(read with { CallId = "second", At = home.Now.AddMinutes(-4) });
            await home.AppendAsync(read with { CallId = "again", At = home.Now.AddMinutes(-3) });
            await home.AppendAsync(read with { CallId = "nobody", At = home.Now.AddMinutes(-2) });
            await home.AppendAsync(home.Agent("first", "again"));
            await home.AppendAsync(home.Agent("second") with { Agent = "helper" });
        })).OpenAsync();

        await Expect(site.Find("saved")).ToHaveTextAsync("1,700");
        await Expect(site.Find("hero")).ToContainTextAsync("over 3 measured calls of 4");
        await Expect(site.Find("unattributed")).ToContainTextAsync("1 read is left out");
        await Expect(site.Find("tile-time")).ToContainTextAsync("-1 round trips not made");
        await Expect(site.Tile("tile-time")).ToHaveTextAsync("-6 s");

        await site.Find("nav-calls").ClickAsync();
        await Expect(site.Find("call")).ToHaveCountAsync(4);
        await site.Find("call").Nth(1).ClickAsync();
        await Expect(site.Find("baseline")).ToHaveTextAsync("0, saved -100");
    }

    [Fact]
    public async Task CallsStoredBeforeAgentsWereKnown_AreNotMeasured_InsteadOfShowingALoss()
    {
        await using var site = await (await StartAsync(browser, static home => home.AppendAsync(home.Call(home.Shop, DashboardHome.FirstSession, "read_text", 4, 400, 1) with { BaselineCharacters = 0, BaselineTokens = 0, RoundTrips = 5 }))).OpenAsync();

        await Expect(site.Find("saved")).ToHaveTextAsync("0");
        await Expect(site.Find("hero")).ToContainTextAsync("No call in this period has a built-in cost to compare with.");
        await Expect(site.Tile("tile-time")).ToHaveTextAsync("0 s");
        await Expect(site.Find("unattributed")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task WithoutAMeasuredCall_TheHeadlineClaimsNothing()
    {
        await using var site = await (await StartAsync(browser, static home => home.AppendAsync(home.Call(home.Shop, DashboardHome.FirstSession, "search_text", 4, 4, 1)))).OpenAsync();

        await Expect(site.Find("saved")).ToHaveTextAsync("0");
        await Expect(site.Find("hero")).ToContainTextAsync("No call in this period has a built-in cost to compare with.");
    }

    private static ILocator Row(DashboardSite site, string tool) => site.Find("tool-table").Locator("tbody tr").Filter(new() { Has = site.Page.GetByText(tool, new() { Exact = true }) });
}
