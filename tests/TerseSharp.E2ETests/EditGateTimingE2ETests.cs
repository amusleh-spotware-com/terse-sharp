namespace TerseSharp.E2ETests;

public sealed class EditGateTimingE2ETests : IAsyncLifetime
{
    private static readonly string FixtureRoot = Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "FixtureSolution");

    private TerseServerProcess server = null!;

    public async ValueTask InitializeAsync() =>
        server = await TerseServerProcess.StartAsync(
            FixtureRoot,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(FixtureRoot, "FixtureSolution.slnx")],
            new Dictionary<string, string> { ["TERSE_GATE_TIMING_MS"] = "0" },
            TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => server.StopAsync();

    [Fact]
    public async Task EditText_OnACsFileOverTheSlowThreshold_EndsWithOneTimingLineNamingEveryPhaseAndTheProjectScope()
    {
        var edit = await server.CallAsync(
            "edit_text",
            new Dictionary<string, object?> { ["path"] = "src/Fixture.Trading/OrderBook.cs", ["oldText"] = "return removed;", ["newText"] = "return  removed;", ["dryRun"] = true },
            TestContext.Current.CancellationToken);

        Assert.Equal(1, edit.Split("\ntiming totalMs=").Length - 1);
        Assert.Contains(" diffMs=", edit, StringComparison.Ordinal);
        Assert.Contains(" shapeMs=", edit, StringComparison.Ordinal);
        Assert.Contains(" realizeMs=", edit, StringComparison.Ordinal);
        Assert.Contains(" compileMs=", edit, StringComparison.Ordinal);
        Assert.Contains(" hintsMs=", edit, StringComparison.Ordinal);
        Assert.Contains(" policyMs=", edit, StringComparison.Ordinal);
        Assert.Contains(" applyMs=", edit, StringComparison.Ordinal);
        Assert.Contains(" gate=project projects=1", edit, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_ASecondGateOverTheSameSolution_FindsTheBaselineAlreadyDiagnosed()
    {
        var root = Path.Combine(TerseServerFixture.RepositoryRoot, "artifacts", "e2e-gatetiming-" + Guid.NewGuid().ToString("N"));
        TerseTempSolution.Copy(FixtureRoot, root);
        var isolated = await TerseServerProcess.StartAsync(
            root,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(root, "FixtureSolution.slnx")],
            new Dictionary<string, string> { ["TERSE_GATE_TIMING_MS"] = "0" },
            TestContext.Current.CancellationToken);

        try
        {
            var arguments = new Dictionary<string, object?> { ["path"] = "src/Fixture.Trading/OrderBook.cs", ["oldText"] = "return removed;", ["newText"] = "return  removed;", ["dryRun"] = true };
            var first = await isolated.CallAsync("edit_text", arguments, TestContext.Current.CancellationToken);
            var second = await isolated.CallAsync("edit_text", arguments, TestContext.Current.CancellationToken);

            Assert.Contains(" realize=", first, StringComparison.Ordinal);
            Assert.DoesNotContain(" realize=cached ", first, StringComparison.Ordinal);
            Assert.Contains(" realize=cached ", second, StringComparison.Ordinal);
        }
        finally
        {
            await isolated.StopAsync();
            Directory.Delete(root, recursive: true);
        }
    }
}
