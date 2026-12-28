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

    [Theory]
    [InlineData("write_text", 1)]
    [InlineData("edit_text", 2)]
    public async Task Gate_OverChangedFilesOrAFolderHoldingCSharp_AlsoValidatesTheUntouchedFileThatReferencesALostKey(string tool, int validated)
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, TestContext.Current.CancellationToken, FieldReportE2ETests.CommittedAsync);
        var expected = string.Create(CultureInfo.InvariantCulture, $"FAILED  validated={validated} (xaml_validate {validated}) remaining=1");

        var lost = await solution.CallAsync(tool, Losing(tool));
        var changed = await solution.CallAsync("gate", []);
        var folder = await solution.CallAsync("gate", new() { ["path"] = "src/Fixture.Trading/Views", ["dryRun"] = true });

        Assert.DoesNotContain("ERROR", lost, StringComparison.Ordinal);
        Assert.StartsWith(expected, changed, StringComparison.Ordinal);
        Assert.Contains("BoundView.xaml:7  XAML003  unresolved resource 'SurfaceBrush'", changed, StringComparison.Ordinal);
        Assert.StartsWith(expected, folder, StringComparison.Ordinal);
        Assert.Contains("unresolved resource 'SurfaceBrush'", folder, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Gate_ForAKeyThatMovedToAnotherDictionary_ValidatesOnlyTheTwoChangedFiles()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, TestContext.Current.CancellationToken, FieldReportE2ETests.CommittedAsync);

        var moved = await solution.CallAsync("edit_text", new()
        {
            ["edits"] = new[]
            {
                new Dictionary<string, object?> { ["path"] = Dark, ["oldText"] = "x:Key=\"SurfaceBrush\"", ["newText"] = "x:Key=\"PanelBrush\"" },
                new Dictionary<string, object?> { ["path"] = "src/Fixture.Trading/Views/Themes/Styles.xaml", ["oldText"] = "<Style x:Key=\"BaseButton\"", ["newText"] = "<SolidColorBrush x:Key=\"SurfaceBrush\" /><Style x:Key=\"BaseButton\"" },
            },
        });
        var changed = await solution.CallAsync("gate", []);

        Assert.DoesNotContain("ERROR", moved, StringComparison.Ordinal);
        Assert.StartsWith("clean  validated=2 (xaml_validate 2) remaining=0", changed, StringComparison.Ordinal);
    }

    private static Dictionary<string, object?> Losing(string tool) => tool is "write_text"
        ? new() { ["path"] = Dark, ["delete"] = true }
        : new() { ["path"] = Dark, ["oldText"] = "x:Key=\"SurfaceBrush\"", ["newText"] = "x:Key=\"PanelBrush\"" };
}
