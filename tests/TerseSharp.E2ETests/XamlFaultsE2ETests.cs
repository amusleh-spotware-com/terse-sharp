namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class XamlFaultsE2ETests
{
    private const string Faulty = "src/Fixture.Trading/Views/Faults.xaml";

    private const string Nested = "src/Fixture.Trading/Views/Nested.xaml";

    private const string Rejecting = """
        {"policy":{"rules":{"xamlRules":{"action":"reject"}},"overrides":[{"paths":["src/Fixture.Trading/Views/Themes/"],"rules":{"xamlRules":{"action":"warn"}}}]}}
        """;

    private const string BothSources = """<ListBox ItemsSource="{Binding Rows}"><ListBoxItem /></ListBox>""";

    private const string ViewModel = """
        namespace Fixture.Trading.Views;

        public sealed class FaultViewModel
        {
            public decimal Total => 1m;

            public bool IsPaid { get; set; }
        }
        """;

    private const string Markup = """
        <UserControl xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                     xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                     xmlns:d="http://schemas.microsoft.com/expression/blend/2008"
                     xmlns:vm="clr-namespace:Fixture.Trading.Views"
                     d:DataContext="{d:DesignInstance Type=vm:FaultViewModel}">
          <StackPanel>
            <TextBox Text="{Binding Total}" />
            <Border Visibility="{Binding IsPaid}" />
            <ListBox ItemsSource="{Binding Rows}" />
            <Button Content="{Binding Total, StringFormat=F2}" />
          </StackPanel>
        </UserControl>
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task XamlValidate_OverAFaultyView_ReportsEachFaultAtItsLineAndTheGateLeavesOutTheAdvice()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token, FaultyAsync);

        var text = (await solution.CallAsync("xaml_validate", new() { ["path"] = Faulty })).Replace('\\', '/');
        var whole = (await solution.CallAsync("xaml_validate", new() { ["scope"] = "solution" })).Replace('\\', '/');
        var gate = await solution.CallAsync("gate", new() { ["path"] = Faulty });

        Assert.Contains("4 issues", text, StringComparison.Ordinal);
        Assert.Contains(Faulty + ":7  XAML007  TextBox writes Text back to FaultViewModel.Total, which has no public setter", text, StringComparison.Ordinal);
        Assert.Contains(Faulty + ":8  XAML010  Border binds Visibility to the bool FaultViewModel.IsPaid", text, StringComparison.Ordinal);
        Assert.Contains(Faulty + ":9  XAML015  ListBox is bound to ItemsSource in a StackPanel", text, StringComparison.Ordinal);
        Assert.Contains(Faulty + ":10  XAML009  Button formats Content with StringFormat", text, StringComparison.Ordinal);
        Assert.Contains(Faulty + ":7  XAML007", whole, StringComparison.Ordinal);
        Assert.StartsWith("FAILED  validated=1 (xaml_validate 1) remaining=3", gate, StringComparison.Ordinal);
        Assert.DoesNotContain("XAML015", gate, StringComparison.Ordinal);
    }

    [Fact]
    public async Task XamlAddElement_ForMarkupThePolicyRejects_IsRefusedAndEditTextMayOverrideIt()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: false, Token, PolicedAsync);
        var path = Path.Combine(solution.Root, Nested);

        var rejected = await solution.CallAsync("xaml_add_element", new() { ["path"] = Nested, ["target"] = "#Outer", ["markup"] = BothSources });
        var kept = await File.ReadAllTextAsync(path, Token);
        var forced = await solution.CallAsync("edit_text", new() { ["path"] = Nested, ["oldText"] = "<TextBlock Text=\"deep\" />", ["newText"] = BothSources, ["allowPolicy"] = true });

        Assert.StartsWith("ERROR PolicyViolation", rejected, StringComparison.Ordinal);
        Assert.Contains("TERSE171", rejected, StringComparison.Ordinal);
        Assert.Contains("ListBox  has ItemsSource and 1 inline item(s), and that throws", rejected, StringComparison.Ordinal);
        Assert.Contains("fix: keep ItemsSource or the inline items, not both", rejected, StringComparison.Ordinal);
        Assert.Contains("edit_text allowPolicy=true", rejected, StringComparison.Ordinal);
        Assert.DoesNotContain("ListBox", kept, StringComparison.Ordinal);
        Assert.Contains("WARNING policy overridden  TERSE171", forced, StringComparison.Ordinal);
        Assert.Contains(BothSources, await File.ReadAllTextAsync(path, Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task XamlWriters_ForAdviceOrUnderARelaxingOverride_LandWithAWarning()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: false, Token, PolicedAsync);

        var advised = await solution.CallAsync("xaml_add_element", new() { ["path"] = Nested, ["target"] = "#Outer", ["markup"] = "<StackPanel><ListBox ItemsSource=\"{Binding Rows}\" /></StackPanel>" });
        var relaxed = await solution.CallAsync("write_text", new()
        {
            ["path"] = "src/Fixture.Trading/Views/Themes/Listed.xaml",
            ["content"] = "<UserControl xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">" + BothSources + "</UserControl>\n",
        });

        Assert.DoesNotContain("ERROR", advised, StringComparison.Ordinal);
        Assert.Contains("WARNING policy  TERSE171", advised, StringComparison.Ordinal);
        Assert.Contains("ListBox  is bound to ItemsSource in a StackPanel", advised, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", relaxed, StringComparison.Ordinal);
        Assert.Contains("WARNING policy  TERSE171", relaxed, StringComparison.Ordinal);
        Assert.Contains("override=src/Fixture.Trading/Views/Themes/", relaxed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task XamlAddElement_WithNoPolicySection_SaysNothingAboutIt()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: false, Token);

        var applied = await solution.CallAsync("xaml_add_element", new() { ["path"] = Nested, ["target"] = "#Outer", ["markup"] = BothSources });

        Assert.Contains("changedLines=", applied, StringComparison.Ordinal);
        Assert.DoesNotContain("policy", applied, StringComparison.OrdinalIgnoreCase);
    }

    private static Task PolicedAsync(string root) => File.WriteAllTextAsync(Path.Combine(root, ".terse.json"), Rejecting, Token);

    private static async Task FaultyAsync(string root)
    {
        await FieldReportE2ETests.CommittedAsync(root);
        await File.WriteAllTextAsync(Path.Combine(root, Faulty), Markup, Token);
        await File.WriteAllTextAsync(Path.Combine(root, "src/Fixture.Trading/Views/FaultViewModel.cs"), ViewModel, Token);
    }
}
