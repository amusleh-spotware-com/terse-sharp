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
            TerseTempSolution.Delete(root);
        }
    }

    [Fact]
    public async Task EditText_LandedWithAllowErrors_TimesItsDiagnosisAndStopsBeforeTheDependentsOnceTheEditedProjectIsBroken()
    {
        var root = Path.Combine(TerseServerFixture.RepositoryRoot, "artifacts", "e2e-forcedtiming-" + Guid.NewGuid().ToString("N"));
        TerseTempSolution.Copy(Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "SelectionSolution"), root);
        var isolated = await TerseServerProcess.StartAsync(
            root,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(root, "SelectionSolution.slnx")],
            new Dictionary<string, string> { ["TERSE_GATE_TIMING_MS"] = "0" },
            TestContext.Current.CancellationToken);

        try
        {
            var caller = await isolated.CallAsync("edit_text", Forced("Add(int left, int right) => left", "Sum(int left, int right) => left"), TestContext.Current.CancellationToken);
            var own = await isolated.CallAsync("edit_text", Forced("Sum(int left, int right) => left", "Total(int left, int right) => Missing(left)"), TestContext.Current.CancellationToken);

            Assert.Equal(1, caller.Split("\ntiming totalMs=").Length - 1);
            Assert.Contains(" gate=dependents projects=2", caller, StringComparison.Ordinal);
            Assert.Contains("CS0117 ", caller, StringComparison.Ordinal);
            Assert.Contains("AdderProbe.cs", caller, StringComparison.Ordinal);
            Assert.DoesNotContain("not compiled", caller, StringComparison.Ordinal);
            Assert.Contains(" gate=dependents projects=1", own, StringComparison.Ordinal);
            Assert.Contains("WARNING introduced errors=+1, landed by allowErrors=true\nCS0103 ", own, StringComparison.Ordinal);
            Assert.Contains("1 dependent project(s) not compiled - get_diagnostics lists their errors", own, StringComparison.Ordinal);
        }
        finally
        {
            await isolated.StopAsync();
            TerseTempSolution.Delete(root);
        }
    }

    [Fact]
    public async Task EditText_AfterAnEditThatLanded_CarriesTheBaselineOverAndStillCountsWhatTheNextEditBreaks()
    {
        var root = Path.Combine(TerseServerFixture.RepositoryRoot, "artifacts", "e2e-carriedbaseline-" + Guid.NewGuid().ToString("N"));
        TerseTempSolution.Copy(FixtureRoot, root);
        var isolated = await TerseServerProcess.StartAsync(
            root,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(root, "FixtureSolution.slnx")],
            new Dictionary<string, string> { ["TERSE_GATE_TIMING_MS"] = "0" },
            TestContext.Current.CancellationToken);

        try
        {
            var landed = await isolated.CallAsync("edit_text", Body("return removed;", "return !!removed;", dryRun: false), TestContext.Current.CancellationToken);
            var next = await isolated.CallAsync("edit_text", Body("return !!removed;", "return absent;", dryRun: true), TestContext.Current.CancellationToken);

            Assert.Contains("OrderBook.cs  changedLines=1", landed, StringComparison.Ordinal);
            Assert.Contains(" realize=cached ", next, StringComparison.Ordinal);
            Assert.Contains("errors=1 (+1)", next, StringComparison.Ordinal);
            Assert.Contains("CS0103 ", next, StringComparison.Ordinal);
        }
        finally
        {
            await isolated.StopAsync();
            TerseTempSolution.Delete(root);
        }
    }

    private static Dictionary<string, object?> Body(string oldText, string newText, bool dryRun) =>
        new() { ["path"] = "src/Fixture.Trading/OrderBook.cs", ["oldText"] = oldText, ["newText"] = newText, ["dryRun"] = dryRun };

    private static Dictionary<string, object?> Forced(string oldText, string newText) =>
        new() { ["path"] = "src/Selection.Core/Adder.cs", ["oldText"] = oldText, ["newText"] = newText, ["allowErrors"] = true };
}
