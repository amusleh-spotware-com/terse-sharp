using TerseSharp.Server;
using static TerseSharp.DashboardTests.DashboardSite;

namespace TerseSharp.DashboardTests;

public sealed class SessionsAndRepositoriesTests(DashboardBrowser browser)
{
    private const string Policy = """{ "policy": { "allowOverride": false, "groups": { "security": "reject" }, "rules": { "comments": "warn", "madeUp": "warn" } } }""";

    [Fact]
    public async Task Sessions_ShowEachRunWithItsFigures_AndLeadToItsCalls()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("sessions");
        var rows = site.Find("session");

        await Expect(rows).ToHaveCountAsync(2);
        await Expect(rows.First.Locator("td")).ToContainTextAsync(["", "cursor", "ledger", "0 ms", "1", "0", "25", "2,975", "0", "20K"]);
        await Expect(rows.Last.Locator("td")).ToContainTextAsync(["", "claude-code", "shop", "6.0 min", "7", "3", "740", "2,700", "3", "20K"]);
        await Expect(site.Page.GetByText("Running", new() { Exact = true })).ToHaveCountAsync(0);
        await rows.Last.Locator("a").ClickAsync();
        await Expect(site.Find("call")).ToHaveCountAsync(7);
    }

    [Fact]
    public async Task Sessions_MarkTheServerThatStillRuns()
    {
        await using var site = await (await StartAsync(browser, static async home =>
        {
            var server = await ServerRecords.StampedAsync(ServerPresence.Current(), TestContext.Current.CancellationToken);

            await ServerRecords.WriteAsync(home.Path, server, TestContext.Current.CancellationToken);
            await home.AppendAsync(home.Call(home.Shop, UsageRecorder.SessionOf(server), "build", 4, 4, 1));
        })).OpenAsync("sessions");

        await Expect(site.Find("session")).ToContainTextAsync("Running");
    }

    [Fact]
    public async Task Sessions_WithoutOne_SaySo()
    {
        await using var site = await (await StartAsync(browser, static _ => Task.CompletedTask)).OpenAsync("sessions");

        await Expect(site.Find("no-sessions")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Repositories_ShowTheirFigures_AndSayWhenTheFolderIsGone()
    {
        await using var site = await StartAsync(browser);

        Directory.Delete(site.Home.Ledger, recursive: true);
        await site.OpenAsync("repositories");

        var cards = site.Find("repository-card");

        await Expect(cards.Locator("h2")).ToHaveTextAsync(["ledger", "shop"]);
        await Expect(cards.First).ToContainTextAsync("Folder is gone");
        await Expect(cards.Last).Not.ToContainTextAsync("Folder is gone");
        await Expect(cards.Last.Locator("dd")).ToHaveTextAsync(["2,700", "7", "4", "3"]);
        await Expect(cards.Last).ToContainTextAsync(site.Home.Shop);
    }

    [Fact]
    public async Task Repositories_WithoutOne_SaySo()
    {
        await using var site = await (await StartAsync(browser, static _ => Task.CompletedTask)).OpenAsync("repositories");

        await Expect(site.Find("no-repositories")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Repository_ShowsItsConfigurationItsPolicyAndWhatEachRuleCaught()
    {
        await using var site = await StartAsync(browser);

        await site.Home.ConfigureAsync(Policy);
        await site.OpenAsync("repositories");
        await site.Find("repository-card").Last.ClickAsync();

        await Expect(site.Tile("tile-saved")).ToHaveTextAsync("2,700");
        await Expect(site.Tile("tile-calls")).ToHaveTextAsync("7");
        await Expect(site.Tile("tile-rejections")).ToHaveTextAsync("1");
        await Expect(site.Tile("tile-warnings")).ToHaveTextAsync("3");
        await Expect(site.Find("card-policy")).ToContainTextAsync("Configured");
        await Expect(site.Find("card-policy").Locator("dd").Last).ToHaveTextAsync("No");
        await Expect(site.Find("ignored")).ToContainTextAsync("madeUp");

        await site.Find("config-file").Locator("summary").ClickAsync();
        await Expect(site.Find("config-file").Locator("pre")).ToHaveTextAsync(Policy);

        await Expect(site.Find("card-rules")).ToContainTextAsync("caught something in this period");
        await Expect(site.Find("card-rules").GetByTestId("rules").Locator("tbody tr")).ToHaveCountAsync(2);
        await Expect(site.Find("rule")).ToHaveCountAsync(2);
        await Expect(site.Find("rule").First.Locator("td")).ToContainTextAsync(["comments", "structure", "warn", "", "0", "3", "0", ""]);
        await Expect(site.Find("rule").Last.Locator("td")).ToContainTextAsync(["securityBasics", "security", "reject", "", "1", "0", "0", ""]);
    }

    [Fact]
    public async Task Repository_RulesNarrowByKind()
    {
        await using var site = await StartAsync(browser);

        await site.Home.ConfigureAsync(Policy);
        await site.OpenAsync("repositories/" + RepositoryIdentity.Key(site.Home.Shop));

        await site.Find("rules-reject").ClickAsync();
        await Expect(site.Find("rule")).ToHaveCountAsync(int.Parse(await site.Find("rejecting").InnerTextAsync(), CultureInfo.InvariantCulture));
        await site.Find("rules-warn").ClickAsync();
        await Expect(site.Find("rule")).ToHaveCountAsync(int.Parse(await site.Find("warning-rules").InnerTextAsync(), CultureInfo.InvariantCulture));
        await site.Find("rules-security").ClickAsync();
        await Expect(site.Find("rule").Filter(new() { HasNotText = "Security" })).ToHaveCountAsync(0);
        await Expect(site.Find("rule").First).ToBeVisibleAsync();
        await site.Find("rules-all").ClickAsync();
        await Expect(site.Find("rule").Filter(new() { HasText = "cognitiveComplexity" })).ToHaveCountAsync(1);
        await site.Find("rules-hits").ClickAsync();
        await Expect(site.Find("rule")).ToHaveCountAsync(2);
    }

    [Fact]
    public async Task Repository_WithoutConfigurationOrHits_SaysTheDefaultsApply()
    {
        await using var site = await StartAsync(browser);

        await site.OpenAsync("repositories/" + RepositoryIdentity.Key(site.Home.Ledger));
        await Expect(site.Find("card-policy")).ToContainTextAsync("Defaults");
        await Expect(site.Find("card-config").GetByTestId("no-config")).ToBeVisibleAsync();
        await Expect(site.Find("no-rules")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Repository_WithABrokenConfiguration_ShowsTheReason()
    {
        await using var site = await StartAsync(browser);

        await site.Home.ConfigureAsync("{ not json");
        await site.OpenAsync("repositories/" + RepositoryIdentity.Key(site.Home.Shop));
        await Expect(site.Find("card-policy")).ToContainTextAsync("Unreadable");
        await Expect(site.Find("policy-failure")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Repository_DeletesItsOwnDataOnly_AfterAQuestion()
    {
        await using var site = await StartAsync(browser);
        var key = RepositoryIdentity.Key(site.Home.Shop);

        await site.OpenAsync("repositories/" + key);
        await site.Find("clear-repository").ClickAsync();
        await site.Find("clear-repository-no").ClickAsync();
        await Expect(site.Tile("tile-calls")).ToHaveTextAsync("7");
        await site.Find("clear-repository").ClickAsync();
        await site.Find("clear-repository-yes").ClickAsync();

        await Expect(site.Find("repository-card").Locator("h2")).ToHaveTextAsync(["ledger"]);
        Assert.DoesNotContain(key, EventStorage.Files(site.Home.Path).Select(static file => file.Directory?.Name));
    }

    [Fact]
    public async Task Repository_ThatWasNeverRecorded_IsNotRead()
    {
        await using var site = await StartAsync(browser);

        site.Expect("404");
        await site.OpenAsync("repositories/other-0000000000");
        await Expect(site.Find("fault")).ToContainTextAsync("this repository has no recorded activity");
    }
}
