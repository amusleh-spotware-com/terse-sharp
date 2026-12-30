using static TerseSharp.DashboardTests.DashboardSite;

namespace TerseSharp.DashboardTests;

public sealed class ProtectionTests(DashboardBrowser browser)
{
    [Theory]
    [InlineData("tile-broken", "1")]
    [InlineData("tile-rejected", "1")]
    [InlineData("tile-warned", "3")]
    [InlineData("tile-security", "1")]
    [InlineData("tile-blocked", "2")]
    [InlineData("tile-refused", "1")]
    public async Task Tile_CountsWhatWasStopped(string tile, string value)
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("protection");

        await Expect(site.Tile(tile)).ToHaveTextAsync(value);
    }

    [Fact]
    public async Task Chart_StacksEveryKind_AndItsTableAddsUpToTheTiles()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("protection");
        var card = site.Find("card-prevented");

        await card.GetByTestId("hit").Last.HoverAsync();
        await Expect(card.GetByTestId("tip").Locator("div")).ToHaveCountAsync(4);
        await site.Find("table-prevented").ClickAsync();
        await Expect(card.Locator("th")).ToHaveTextAsync(["When", "Built-in tool blocked", "Edit rolled back", "Rejected by policy", "Unsafe call refused"]);

        var cells = await card.Locator("tbody td.number").AllTextContentsAsync();

        Assert.Equal(5, cells.Sum(static cell => int.Parse(cell, CultureInfo.InvariantCulture)));
    }

    [Fact]
    public async Task Refusals_NameEachErrorInWords_AndLeadToItsCalls()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("protection");
        var bars = site.Find("card-refusals").GetByTestId("bar");

        await Expect(bars.Locator("span")).ToHaveTextAsync(["Ambiguous symbol", "Compile regression", "Policy violation"]);
        await bars.Nth(1).ClickAsync();
        await Expect(site.Find("call")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task Blocks_ShowWhatWasTried_AndTheToolNamedInstead()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("protection");

        await Expect(site.Find("card-replacements").GetByTestId("bar").Locator("span")).ToHaveTextAsync(["build", "search_text"]);
        await Expect(site.Find("card-blocks").GetByTestId("blocks").Locator("tbody tr")).ToHaveCountAsync(2);
        await Expect(site.Find("block").First.Locator("td")).ToContainTextAsync(["", "Bash", "dotnet build", "build", "ledger"]);
    }

    [Fact]
    public async Task Findings_ShowRuleVerdictAndPlace_AndNarrowToSecurity()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("protection");
        var rows = site.Find("finding");

        await Expect(site.Find("findings").Locator("tbody tr")).ToHaveCountAsync(2);
        await Expect(rows.First).ToContainTextAsync(DashboardHome.CommentsId);
        await Expect(rows.First).ToContainTextAsync("shop, by add_member");
        await Expect(rows.First.Locator("td")).ToContainTextAsync(["", "comments", "Warned x3", "src/Cart.cs", "3 Cart.Add has a comment"]);
        await site.Find("security-only").CheckAsync(new() { Force = true });
        await Expect(rows).ToHaveCountAsync(1);
        await Expect(rows.First.Locator("td")).ToContainTextAsync(["", "securityBasics", "Rejected", "src/Pay.cs:12", "builds SQL from text"]);
        await rows.First.Locator("a").ClickAsync();
        await Expect(site.Find("drawer").Locator("h2")).ToHaveTextAsync("replace_symbol");
    }

    [Fact]
    public async Task Findings_PastTwentyFive_AreShownOnRequest()
    {
        await using var site = await (await StartAsync(browser, static home => home.AppendAsync(home.Call(home.Shop, DashboardHome.FirstSession, "edit_text", 4, 4, 1) with
        {
            Findings = [.. Enumerable.Range(1, 30).Select(static line => new RuleFinding(DashboardHome.CommentsId, FindingVerdict.Overridden, 1, string.Create(CultureInfo.InvariantCulture, $"src/A.cs:{line}"), "A  comment"))],
        }))).OpenAsync("protection");

        await Expect(site.Find("finding")).ToHaveCountAsync(25);
        await site.Find("more-findings").ClickAsync();
        await Expect(site.Find("finding")).ToHaveCountAsync(30);
        await Expect(site.Find("finding").First).ToContainTextAsync("Overridden");
    }

    [Fact]
    public async Task OverriddenFinding_IsShownButNotCountedAsPrevented()
    {
        await using var site = await (await StartAsync(browser, static home => home.AppendAsync(home.Call(home.Shop, DashboardHome.FirstSession, "edit_text", 4, 4, 1) with
        {
            Findings = [new(DashboardHome.SecurityId, FindingVerdict.Overridden, 1, "src/A.cs:1", "A  x")],
        }))).OpenAsync("protection");

        await Expect(site.Find("finding")).ToContainTextAsync("Overridden");
        await Expect(site.Tile("tile-security")).ToHaveTextAsync("0");
    }

    [Fact]
    public async Task Rules_AreRankedByWhatTheyCaught_AndLeadToTheirCalls()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("protection");
        var bars = site.Find("card-caught").GetByTestId("bar");

        await Expect(bars.Locator("span")).ToHaveTextAsync(["comments", "securityBasics"]);
        await Expect(bars.Locator("em")).ToHaveTextAsync(["3", "1"]);
        await bars.First.ClickAsync();
        await Expect(site.Find("call")).ToHaveCountAsync(2);
    }

    [Fact]
    public async Task WithNothingStopped_EachPartSaysSo()
    {
        await using var site = await (await StartAsync(browser, static _ => Task.CompletedTask)).OpenAsync("protection");

        await Expect(site.Find("no-findings")).ToBeVisibleAsync();
        await Expect(site.Find("no-blocks")).ToContainTextAsync("terse install --guard");
        await Expect(site.Find("card-refusals")).ToContainTextAsync("Nothing in this period.");
    }
}
