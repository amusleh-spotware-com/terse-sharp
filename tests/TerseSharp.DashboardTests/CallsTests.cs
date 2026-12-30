using static TerseSharp.DashboardTests.DashboardSite;

namespace TerseSharp.DashboardTests;

public sealed class CallsTests(DashboardBrowser browser)
{
    [Fact]
    public async Task Table_ShowsEachCallWithItsTokensSavingAndTime()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("calls");
        var rows = site.Find("call");

        await Expect(rows).ToHaveCountAsync(8);
        await Expect(rows.First.Locator("td")).ToContainTextAsync(["", "build", "ledger", "ok", "10", "25", "2,975", "6.0 s", "3 min"]);
        await Expect(rows.Nth(2).Locator("td")).ToContainTextAsync(["", "search_text", "shop", "ok", "10", "300", "\u2013", "60 ms", "12 s"]);
        await Expect(rows.Nth(3).Locator("td").Last).ToHaveTextAsync("\u2013");
        await Expect(rows.Nth(3)).ToContainTextAsync("3 warned");
        await Expect(rows.Nth(4)).ToContainTextAsync("Policy violation");
        await Expect(rows.Nth(4)).ToContainTextAsync("1 rejected");
        await Expect(site.Find("range")).ToHaveTextAsync("1-8 of 8");
        await Expect(site.Find("previous")).ToBeDisabledAsync();
        await Expect(site.Find("next")).ToBeDisabledAsync();
    }

    [Theory]
    [InlineData("errors", 3)]
    [InlineData("prevented", 3)]
    [InlineData("policy", 2)]
    [InlineData("", 8)]
    public async Task Outcome_KeepsOnlyTheCallsItNames(string outcome, int count)
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("calls?outcome=errors");

        await site.Find("outcome-" + outcome).ClickAsync();
        await Expect(site.Find("call")).ToHaveCountAsync(count);
        await Expect(site.Find("outcome-" + outcome)).ToHaveAttributeAsync("aria-checked", "true");
    }

    [Fact]
    public async Task ToolAndSearch_NarrowTogether_AndLiveInTheAddress()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("calls");

        await site.Find("tool").SelectOptionAsync("replace_symbol");
        await Expect(site.Find("call")).ToHaveCountAsync(2);
        await site.Find("search").FillAsync("regression");
        await site.Find("search").PressAsync("Enter");
        await Expect(site.Find("call")).ToHaveCountAsync(1);
        Assert.EndsWith("/calls?tool=replace_symbol&text=regression", site.Page.Url, StringComparison.Ordinal);

        await site.Page.ReloadAsync();
        await Expect(site.Find("call")).ToHaveCountAsync(1);
        await site.Find("search").FillAsync("nothing like this");
        await site.Find("search").PressAsync("Enter");
        await Expect(site.Find("no-calls")).ToContainTextAsync("No call matches");
        await site.Find("search").FillAsync(string.Empty);
        await site.Find("search").PressAsync("Enter");
        await site.Find("tool").SelectOptionAsync(string.Empty);
        await Expect(site.Find("call")).ToHaveCountAsync(8);
    }

    [Fact]
    public async Task Pager_WalksOlderAndNewerPages()
    {
        await using var site = await (await StartAsync(browser, static async home =>
        {
            foreach (var minute in Enumerable.Range(1, 60))
                await home.AppendAsync(home.Call(home.Shop, DashboardHome.FirstSession, "find_files", 4, 4 * minute, minute));
        })).OpenAsync("calls");

        await Expect(site.Find("range")).ToHaveTextAsync("1-50 of 60");
        await site.Find("next").ClickAsync();
        await Expect(site.Find("range")).ToHaveTextAsync("51-60 of 60");
        await Expect(site.Find("call").Last.Locator("td").Nth(5)).ToHaveTextAsync("60");
        await Expect(site.Find("next")).ToBeDisabledAsync();
        await site.Find("previous").ClickAsync();
        await Expect(site.Find("range")).ToHaveTextAsync("1-50 of 60");
    }

    [Fact]
    public async Task Drawer_ShowsTheWholeCall_AndClosesByButtonEscapeAndBackdrop()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("calls");
        var drawer = site.Find("drawer");

        await site.Find("call").Last.ClickAsync();
        await Expect(drawer.Locator("dd")).ToContainTextAsync(["", "shop", DashboardHome.FirstSession, "claude-code", "1.2.3", "10 ms", "10", "100", "1,000, saved 900", "none counted"]);
        await Expect(site.Find("arguments")).ToHaveTextAsync("{\n  \"path\": \"src/Pay.cs\"\n}", new() { UseInnerText = true });
        await Expect(site.Find("answer")).ToHaveTextAsync("Pay  class public", new() { UseInnerText = true });
        await Expect(site.Find("clipped")).ToBeVisibleAsync();

        await site.Find("copy-arguments").ClickAsync();
        await Expect(site.Find("copy-arguments")).ToHaveTextAsync("Copied");
        Assert.Equal("{\"path\":\"src/Pay.cs\"}", await site.Page.EvaluateAsync<string>("navigator.clipboard.readText()"));

        await site.Find("close").ClickAsync();
        await Expect(drawer).ToHaveCountAsync(0);
        await site.Find("call").First.FocusAsync();
        await site.Page.Keyboard.PressAsync("Enter");
        await Expect(drawer.Locator("h2")).ToHaveTextAsync("build");
        await site.Page.Keyboard.PressAsync("Escape");
        await Expect(drawer).ToHaveCountAsync(0);
        await site.Find("call").First.ClickAsync();
        await site.Page.Locator(".scrim").ClickAsync(new() { Position = new() { X = 20, Y = 20 } });
        await Expect(drawer).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Drawer_ShowsWhatThePolicySaid_AndLeadsToTheSession()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("calls?outcome=policy");

        await site.Find("call").Last.ClickAsync();
        await Expect(site.Find("drawer-finding")).ToContainTextAsync("Rejected");
        await Expect(site.Find("drawer-finding")).ToContainTextAsync("securityBasics");
        await Expect(site.Find("drawer-finding")).ToContainTextAsync("src/Pay.cs:12");
        await Expect(site.Find("baseline")).ToHaveTextAsync("not measured");
        await Expect(site.Find("arguments")).ToHaveTextAsync("none kept");

        await site.Find("drawer-session").ClickAsync();
        await Expect(site.Find("drawer")).ToHaveCountAsync(0);
        await Expect(site.Find("call")).ToHaveCountAsync(7);
        await site.Find("any-session").ClickAsync();
        await Expect(site.Find("call")).ToHaveCountAsync(8);
    }

    [Fact]
    public async Task Drawer_ForACallThatWasDeleted_SaysSo()
    {
        await using var site = await StartAsync(browser);

        site.Expect("404");
        await site.OpenAsync("calls?id=999");
        await Expect(site.Find("call-gone")).ToContainTextAsync("this call is no longer stored");
    }
}
