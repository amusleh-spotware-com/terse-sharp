namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class MarkupGateE2ETests
{
    private const string Dark = "src/Fixture.Trading/Views/Themes/Dark.xaml";

    [Theory]
    [InlineData("write_text")]
    [InlineData("edit_text")]
    public async Task Gate_ForAnUntouchedReferenceWhoseKeyAnotherFileLost_FailsAndKeepsAnOldBrokenOnePreExisting(string tool)
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, TestContext.Current.CancellationToken, FieldReportE2ETests.CommittedAsync);
        var view = new Dictionary<string, object?> { ["path"] = "src/Fixture.Trading/Views/BoundView.xaml" };

        var before = await solution.CallAsync("gate", view);
        var lost = await solution.CallAsync(tool, Losing(tool));
        var after = await solution.CallAsync("gate", view);
        var old = await solution.CallAsync("gate", new() { ["path"] = "src/Fixture.Trading/Views/OrderView.xaml" });

        Assert.StartsWith("clean  validated=1 (xaml_validate 1) remaining=0", before, StringComparison.Ordinal);
        Assert.DoesNotContain("preExisting=", before, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", lost, StringComparison.Ordinal);
        Assert.StartsWith("FAILED  validated=1 (xaml_validate 1) remaining=1", after, StringComparison.Ordinal);
        Assert.Contains("unresolved resource 'SurfaceBrush'", after, StringComparison.Ordinal);
        Assert.StartsWith("clean  validated=1 (xaml_validate 1) remaining=0  preExisting=3", old, StringComparison.Ordinal);
    }

    private static Dictionary<string, object?> Losing(string tool) => tool is "write_text"
        ? new() { ["path"] = Dark, ["delete"] = true }
        : new() { ["path"] = Dark, ["oldText"] = "x:Key=\"SurfaceBrush\"", ["newText"] = "x:Key=\"PanelBrush\"" };
}
