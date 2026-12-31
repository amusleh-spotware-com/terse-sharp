using static TerseSharp.DashboardTests.DashboardSite;

namespace TerseSharp.DashboardTests;

public sealed class SettingsTests(DashboardBrowser browser)
{
    [Fact]
    public async Task Recording_TurnsOffAndOnAgain_AndThePageSaysWhich()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("settings");
        var toggle = site.Find("recording");

        await Expect(toggle).ToBeCheckedAsync();
        await toggle.UncheckAsync(new() { Force = true });
        await Expect(site.Find("not-recording")).ToBeVisibleAsync();
        Assert.False((await site.Home.SettingsAsync()).Enabled);

        await site.Find("nav-overview").ClickAsync();
        await site.Find("not-recording").Locator("a").ClickAsync();
        await toggle.CheckAsync(new() { Force = true });
        await Expect(site.Find("not-recording")).ToHaveCountAsync(0);
        Assert.True((await site.Home.SettingsAsync()).Enabled);
    }

    [Fact]
    public async Task Form_SavesEveryValue_AndShowsThemAfterAReload()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("settings");

        await site.Find("keep-days").FillAsync("90");
        await site.Find("keep-megabytes").FillAsync("128");
        await site.Find("keep-characters").FillAsync("0");
        await site.Find("price").FillAsync("2.5");
        await Expect(site.Find("turn-seconds")).ToHaveValueAsync("6");
        await site.Find("turn-seconds").FillAsync("12");
        await site.Find("save").ClickAsync();
        await Expect(site.Find("told")).ToHaveTextAsync("Saved");
        Assert.Equal(new DashboardSettings(true, 90, 128, 0) { PricePerMillion = 2.5m, SecondsPerTurn = 12 }, await site.Home.SettingsAsync());
        await Expect(site.Find("size")).ToContainTextAsync("of 128 MB");

        await site.Page.ReloadAsync();
        await Expect(site.Find("keep-days")).ToHaveValueAsync("90");
        await Expect(site.Find("price")).ToHaveValueAsync("2.5");
        await Expect(site.Find("turn-seconds")).ToHaveValueAsync("12");
    }

    [Theory]
    [InlineData("keep-days", "0")]
    [InlineData("turn-seconds", "601")]
    [InlineData("turn-seconds", "-1")]
    public async Task Form_WithAValueOutOfRange_SavesNothing(string field, string value)
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("settings");

        await site.Find(field).FillAsync(value);
        await site.Find("save").ClickAsync();
        Assert.False(await site.Find(field).EvaluateAsync<bool>("input => input.validity.valid"));
        await Expect(site.Find("told")).ToHaveCountAsync(0);
        Assert.Equal(DashboardSettings.Default with { Enabled = true }, await site.Home.SettingsAsync());
    }

    [Fact]
    public async Task Storage_SaysWhatNoFigureHolds_AndWhenTheFirstEventWas()
    {
        await using var site = await StartAsync(browser);
        var first = TimeZoneInfo.ConvertTime(site.Home.Now.AddDays(-10), TimeZoneInfo.Local);

        await site.OpenAsync("settings");
        await Expect(site.Find("left-out")).ToHaveTextAsync("nothing");
        await Expect(site.Find("card-storage")).ToContainTextAsync(first.ToString("MMM d, HH:mm:ss", CultureInfo.InvariantCulture));

        await File.AppendAllTextAsync(EventStorage.Files(site.Home.Path)[0].FullName, "not json\n", TestContext.Current.CancellationToken);
        await site.Home.AppendAsync(site.Home.Call(site.Home.Shop, DashboardHome.FirstSession, "build", 4, 4, -3 * 24 * 60));
        await Expect(site.Find("left-out")).ToHaveTextAsync("1 line that cannot be read, 1 event dated later than now");
        await site.Find("nav-overview").ClickAsync();
        await Expect(site.Tile("tile-calls")).ToHaveTextAsync("8");
    }

    [Fact]
    public async Task ShorterDays_DropOldDataAtOnce()
    {
        await using var site = await StartAsync(browser);
        var old = EventStorage.Files(site.Home.Path).MinBy(static file => file.Name) ?? throw new InvalidOperationException("nothing was seeded");

        old.LastWriteTimeUtc = site.Home.Now.UtcDateTime.AddDays(-10);
        await site.OpenAsync("settings");
        await Expect(site.Find("files")).ToHaveTextAsync("12");
        await site.Find("keep-days").FillAsync("5");
        await site.Find("save").ClickAsync();
        await Expect(site.Find("files")).ToHaveTextAsync("11");
    }

    [Fact]
    public async Task Storage_ShowsWhereAndHowMuch_AndDeletesEverythingAfterAQuestion()
    {
        await using var site = await (await StartAsync(browser)).OpenAsync("settings");

        await Expect(site.Find("card-storage").GetByTestId("folder")).ToHaveTextAsync(DashboardFolder.Root(site.Home.Path));
        await Expect(site.Find("files")).ToHaveTextAsync("12");
        await site.Find("clear-all").ClickAsync();
        await site.Find("clear-all-no").ClickAsync();
        await Expect(site.Find("files")).ToHaveTextAsync("12");
        await site.Find("clear-all").ClickAsync();
        await site.Find("clear-all-yes").ClickAsync();
        await Expect(site.Find("told")).ToHaveTextAsync("Deleted 12 files");
        await Expect(site.Find("files")).ToHaveTextAsync("0");
        Assert.Empty(EventStorage.Files(site.Home.Path));
        Assert.True((await site.Home.SettingsAsync()).Enabled);

        await site.Find("nav-overview").ClickAsync();
        await Expect(site.Find("no-calls")).ToBeVisibleAsync();
    }
}
