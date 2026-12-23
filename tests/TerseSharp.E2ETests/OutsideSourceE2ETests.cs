namespace TerseSharp.E2ETests;

public sealed class OutsideSourceE2ETests : IAsyncLifetime
{
    private const string Generated = "namespace Client;\n\npublic class BondDto\n{\n    public decimal Accrued(int days)\n    {\n        return days * 2m;\n    }\n\n    public string? Isin { get; set; }\n}\n";

    private readonly string home = Directory.CreateTempSubdirectory("terse-e2e-outside-").FullName;

    private TerseServerProcess server = null!;

    private string ClientPath => Path.Combine(home, "generated", "ApiClient.cs");

    public async ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(Path.Combine(home, ".git"));
        Directory.CreateDirectory(Path.GetDirectoryName(ClientPath)!);
        await File.WriteAllTextAsync(ClientPath, Generated, TestContext.Current.CancellationToken);

        server = await TerseServerProcess.StartAsync(
            home,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all"],
            new Dictionary<string, string> { ["TERSE_UPDATE"] = "0", ["TERSE_HOME"] = home, ["TERSE_CALL_TIMING_MS"] = "0" },
            TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await server.StopAsync();
        TerseTempSolution.Delete(home);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetSymbolSource_ForAFileOutsideEveryWorkspace_ReadsTheMemberFromItsSyntax(bool anotherWorkspaceIsLoaded)
    {
        await LoadAsync(anotherWorkspaceIsLoaded);

        var one = await CallAsync("get_symbol_source", new() { ["path"] = ClientPath, ["symbolId"] = "BondDto.Accrued" });
        var batch = await CallAsync("get_symbol_source", new() { ["path"] = ClientPath, ["symbolIds"] = new[] { "BondDto.Isin", "BondDto.Missing" } });

        Assert.Contains("return days * 2m;", one, StringComparison.Ordinal);
        Assert.Contains("outside-workspace", one, StringComparison.Ordinal);
        Assert.Contains("HEURISTIC", one, StringComparison.Ordinal);
        Assert.Contains("public string? Isin { get; set; }", batch, StringComparison.Ordinal);
        Assert.Contains("NOT_RESOLVED BondDto.Missing", batch, StringComparison.Ordinal);
        Assert.Contains("1/2 symbols", batch, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetFileOutline_ForAFileOutsideEveryWorkspace_ListsItsMembers(bool anotherWorkspaceIsLoaded)
    {
        await LoadAsync(anotherWorkspaceIsLoaded);

        var outline = await CallAsync("get_file_outline", new() { ["path"] = ClientPath });

        Assert.Contains("BondDto.Accrued", outline, StringComparison.Ordinal);
        Assert.Contains("BondDto.Isin", outline, StringComparison.Ordinal);
        Assert.Contains("outside-workspace", outline, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_ForAnOutsideFileThatIsNotOnDisk_IsStillRefusedWithARemedy()
    {
        var text = await CallAsync("get_symbol_source", new() { ["path"] = Path.Combine(home, "Absent.cs"), ["symbolId"] = "BondDto.Accrued" });

        Assert.StartsWith("ERROR ", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACallPastTheTimingThreshold_EndsWithTheServersOwnTimeAndTheWriteQueueWait()
    {
        var text = await CallAsync("read_text", new() { ["path"] = ClientPath, ["verbose"] = true });

        Assert.Matches(@"timing callMs=\d+ writeQueueMs=0 - the server's own time for this call", text);
    }

    private async Task LoadAsync(bool requested)
    {
        if (requested)
            await CallAsync("load_workspace", new() { ["path"] = Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx") });
    }

    private Task<string> CallAsync(string tool, Dictionary<string, object?> arguments) =>
        server.CallAsync(tool, arguments, TestContext.Current.CancellationToken);
}
