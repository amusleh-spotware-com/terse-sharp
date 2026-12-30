namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class XamlScopesE2ETests
{
    private const string Scoped = "src/Fixture.Trading/Views/Scoped.xaml";

    private const string Templates = "src/Fixture.Trading/Views/Templates.xaml";

    private const string ScopedMarkup = """
        <UserControl xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                     xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <UserControl.Resources>
            <ControlTemplate x:Key="Flat" TargetType="Button"><Border x:Name="Frame" /></ControlTemplate>
            <ControlTemplate x:Key="Round" TargetType="Button"><Border x:Name="Frame" /></ControlTemplate>
            <ControlTemplate x:Key="Twice" TargetType="Button">
              <Grid>
                <Border x:Name="Frame" />
                <Border x:Name="Frame" />
              </Grid>
            </ControlTemplate>
            <Style x:Key="Flat" TargetType="Button" />
          </UserControl.Resources>
          <Grid x:Name="Frame">
            <Grid.Resources>
              <Style x:Key="Flat" TargetType="Button" />
            </Grid.Resources>
            <Border x:Name="Frame" />
          </Grid>
          <UserControl.InputBindings><KeyBinding Key="F5" /><KeyBinding Key="F5" Modifiers="Control" /></UserControl.InputBindings>
        </UserControl>
        """;

    private const string TemplatesMarkup = """
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <ControlTemplate x:Key="Flat" TargetType="Button"><Border x:Name="Frame" /></ControlTemplate>
          <ControlTemplate x:Key="Round" TargetType="Button"><Border x:Name="Frame" /></ControlTemplate>
        </ResourceDictionary>
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task XamlValidate_ForNamesAndKeysRepeatedAcrossScopes_ReportsOnlyTheOnesRepeatedInOne()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token, ScopedAsync);

        var text = (await solution.CallAsync("xaml_validate", new() { ["path"] = Scoped })).Replace('\\', '/');
        var whole = (await solution.CallAsync("xaml_validate", new() { ["scope"] = "solution" })).Replace('\\', '/');
        var gate = await solution.CallAsync("gate", new() { ["path"] = Templates });

        string[] expected =
        [
            Scoped + ":9  XAML002  duplicate x:Name 'Frame'",
            Scoped + ":12  XAML001  duplicate x:Key 'Flat'",
            Scoped + ":18  XAML002  duplicate x:Name 'Frame'",
        ];

        Assert.Equal(expected, Duplicates(text));
        Assert.Equal(expected, Duplicates(whole).Where(static line => line.StartsWith(Scoped, StringComparison.Ordinal)));
        Assert.DoesNotContain(Templates, whole, StringComparison.Ordinal);
        Assert.StartsWith("clean  validated=1 (xaml_validate 1)", gate, StringComparison.Ordinal);
    }

    private static string[] Duplicates(string text) =>
        [.. text.Split('\n').Select(static line => line.TrimEnd()).Where(static line => line.Contains("duplicate x:", StringComparison.Ordinal))];

    private static async Task ScopedAsync(string root)
    {
        await FieldReportE2ETests.CommittedAsync(root);
        await File.WriteAllTextAsync(Path.Combine(root, Scoped), ScopedMarkup, Token);
        await File.WriteAllTextAsync(Path.Combine(root, Templates), TemplatesMarkup, Token);
    }
}
